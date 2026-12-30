using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Users.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Users;

/// <summary>
/// Users &amp; roles (Super admin only). Safeguards: the last active Super admin can't be deactivated or demoted, and
/// nobody can deactivate or reset their own account here. Deactivating or changing a role ends the person's sessions
/// within a minute (the security stamp changes).
/// </summary>
public sealed class UserService(AppDbContext db, UserManager<User> users, IAdminActionLog actionLog)
{
    public const string LastSuperAdminCode = "last_super_admin";
    public const string OwnAccountCode = "own_account";

    /// <summary>Serialises changes that could remove the last Super admin (two admins demoting each other at once).</summary>
    private const long SuperAdminLockKey = 7_301_001;

    public async Task<IReadOnlyList<UserResponse>> ListAsync(CancellationToken ct = default)
    {
        var rows = await Project(db.Users.AsNoTracking()).ToListAsync(ct);
        var list = new List<UserResponse>(rows.Count);
        foreach (var row in rows) list.Add(await ToResponseAsync(row));
        return list
            .OrderByDescending(u => u.IsActive).ThenBy(u => u.FirstName).ThenBy(u => u.LastName).ToList();
    }

    public async Task<ServiceResult<UserResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await Project(db.Users.AsNoTracking().Where(u => u.Id == id)).FirstOrDefaultAsync(ct);
        return row is null ? ServiceError.NotFound("User") : await ToResponseAsync(row);
    }

    public async Task<ServiceResult<UserResponse>> CreateAsync(CreateUserRequest request, CancellationToken ct = default)
    {
        if (!IsRole(request.Role)) return BadRole();

        var email = request.Email.Trim();
        var user = new User
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            MustChangePassword = true,
        };

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var created = await users.CreateAsync(user, request.TemporaryPassword);
            if (!created.Succeeded)
            {
                if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                    return ServiceError.Conflict("There is already an account with this email.");
                return PasswordErrors(created);
            }
            var role = await users.AddToRoleAsync(user, request.Role);
            if (!role.Succeeded) throw new InvalidOperationException($"Couldn't assign role {request.Role}.");
            await tx.CommitAsync(ct);
        }

        actionLog.Write("UserCreated", nameof(User), user.Id, new { request.Role });
        return (await GetAsync(user.Id, ct)).Value!;
    }

    public async Task<ServiceResult<UserResponse>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default)
    {
        if (!IsRole(request.Role)) return BadRole();

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await LockSuperAdminsAsync(ct);
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null) return ServiceError.NotFound("User");

            var current = (await users.GetRolesAsync(user)).ToList();
            var roleChanges = !(current.Count == 1 && current[0] == request.Role);
            if (roleChanges && current.Contains(Roles.SuperAdmin) && request.Role != Roles.SuperAdmin
                && user.IsActive && await OtherActiveSuperAdminsAsync(user.Id, ct) == 0)
                return ServiceError.Conflict("This is the only active Super admin. Make someone else Super admin first.",
                    Code(LastSuperAdminCode));

            user.FirstName = request.FirstName.Trim();
            user.LastName = request.LastName.Trim();
            Ensure(await users.UpdateAsync(user));
            if (roleChanges)
            {
                Ensure(await users.RemoveFromRolesAsync(user, current));
                Ensure(await users.AddToRoleAsync(user, request.Role));
                Ensure(await users.UpdateSecurityStampAsync(user));   // signs them out, so they come back with the new role
            }
            await tx.CommitAsync(ct);

            if (roleChanges)
                actionLog.Write("UserRoleChanged", nameof(User), id, new { From = string.Join(",", current), To = request.Role });
            else
                actionLog.Write("UserUpdated", nameof(User), id);
        }
        return await GetAsync(id, ct);
    }

    public async Task<ServiceResult<UserResponse>> DeactivateAsync(Guid id, Guid currentUserId, CancellationToken ct = default)
    {
        if (id == currentUserId)
            return ServiceError.Conflict("You can't deactivate your own account.", Code(OwnAccountCode));

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await LockSuperAdminsAsync(ct);
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null) return ServiceError.NotFound("User");
            if (!user.IsActive) return (await GetAsync(id, ct)).Value!;

            if (await users.IsInRoleAsync(user, Roles.SuperAdmin) && await OtherActiveSuperAdminsAsync(user.Id, ct) == 0)
                return ServiceError.Conflict("This is the only active Super admin and can't be deactivated.", Code(LastSuperAdminCode));

            user.IsActive = false;
            Ensure(await users.UpdateAsync(user));
            Ensure(await users.UpdateSecurityStampAsync(user));   // ends their sessions
            await tx.CommitAsync(ct);
        }

        actionLog.Write("UserDeactivated", nameof(User), id);
        return await GetAsync(id, ct);
    }

    public async Task<ServiceResult<UserResponse>> ReactivateAsync(Guid id, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null) return ServiceError.NotFound("User");
        if (!user.IsActive)
        {
            user.IsActive = true;
            Ensure(await users.UpdateAsync(user));
            actionLog.Write("UserReactivated", nameof(User), id);
        }
        return await GetAsync(id, ct);
    }

    /// <summary>Sets a new temporary password (they must change it on sign-in), clears any lockout and ends their sessions.</summary>
    public async Task<ServiceResult<UserResponse>> ResetPasswordAsync(Guid id, ResetPasswordRequest request, Guid currentUserId, CancellationToken ct = default)
    {
        if (id == currentUserId)
            return ServiceError.Conflict("Use Change password for your own account.", Code(OwnAccountCode));

        var user = await users.FindByIdAsync(id.ToString());
        if (user is null) return ServiceError.NotFound("User");

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Checks the password rules and changes the security stamp.
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, request.TemporaryPassword);
            if (!reset.Succeeded) return PasswordErrors(reset);

            user.MustChangePassword = true;
            Ensure(await users.UpdateAsync(user));
            Ensure(await users.SetLockoutEndDateAsync(user, null));
            Ensure(await users.ResetAccessFailedCountAsync(user));
            await tx.CommitAsync(ct);
        }

        actionLog.Write("UserPasswordReset", nameof(User), id);
        return await GetAsync(id, ct);
    }

    // ---------- Helpers ----------

    private sealed record UserRow(User User, IEnumerable<string?> Roles);

    private IQueryable<UserRow> Project(IQueryable<User> query) => query.Select(u => new UserRow(u,
        db.UserRoles.Where(ur => ur.UserId == u.Id).Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name).ToList()));

    /// <summary>Lockout is asked of Identity, which sets it with its own clock.</summary>
    private async Task<UserResponse> ToResponseAsync(UserRow row)
    {
        var u = row.User;
        return new UserResponse(
            u.Id, u.Email ?? "", u.FirstName, u.LastName,
            // SuperAdmin wins if someone somehow has both.
            row.Roles.Contains(Roles.SuperAdmin) ? Roles.SuperAdmin : row.Roles.FirstOrDefault(),
            u.IsActive, u.MustChangePassword, await users.IsLockedOutAsync(u), u.LastLoginAt, u.CreatedAt);
    }

    private Task<int> OtherActiveSuperAdminsAsync(Guid userId, CancellationToken ct) =>
        db.Users.CountAsync(u => u.Id != userId && u.IsActive &&
            db.UserRoles.Any(ur => ur.UserId == u.Id &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)), ct);

    private Task LockSuperAdminsAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SuperAdminLockKey})", ct);

    private static bool IsRole(string role) => Roles.All.Contains(role);

    private static ServiceError BadRole() =>
        ServiceError.Validation("role", $"Choose one of: {string.Join(", ", Roles.All)}.");

    private static ServiceError PasswordErrors(IdentityResult result) =>
        ServiceError.Validation(new Dictionary<string, string[]> { ["temporaryPassword"] = result.Errors.Select(e => e.Description).ToArray() });

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private static Dictionary<string, object?> Code(string code) => new() { ["code"] = code };
}
