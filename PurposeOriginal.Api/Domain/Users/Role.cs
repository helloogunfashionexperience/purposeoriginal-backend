using Microsoft.AspNetCore.Identity;

namespace PurposeOriginal.Api.Domain.Users;

public class Role : IdentityRole<Guid>
{
    public Role() => Id = Guid.CreateVersion7();
    public Role(string name) : this() => Name = name;
}
