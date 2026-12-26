using PurposeOriginal.Api.Infrastructure.Auth;

namespace PurposeOriginal.Api.Infrastructure.Common;

/// <summary>
/// The MVP's admin action log: one structured log line per important admin action (who, what, which record).
/// There is no AuditLog table yet. Never pass health answers or passwords in <c>details</c>.
/// </summary>
public interface IAdminActionLog
{
    void Write(string action, string entity, Guid? entityId, object? details = null);
}

public sealed class AdminActionLog(IHttpContextAccessor http, ILoggerFactory loggerFactory) : IAdminActionLog
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("AdminAction");

    public void Write(string action, string entity, Guid? entityId, object? details = null)
    {
        var userId = http.HttpContext?.User.GetUserId();
        _logger.LogInformation(
            "AdminAction {Action} on {Entity} {EntityId} by {UserId} {@Details}",
            action, entity, entityId, userId, details);
    }
}
