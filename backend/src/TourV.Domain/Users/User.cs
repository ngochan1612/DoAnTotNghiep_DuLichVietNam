using Microsoft.AspNetCore.Identity;
using TourV.Domain.Common;

namespace TourV.Domain.Users;

public class User : IdentityUser<Guid>, IAuditable
{
    public User()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }

    /// <summary>TK06: the account was deleted; personal data removed, remaining content shown as anonymous.</summary>
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }

    public const string DeletedDisplayName = "Người dùng đã xóa";

    /// <summary>FullName without diacritics (XH05 user search). Kept in sync by AppDbContext.SaveChanges.</summary>
    public string SearchName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}

public class Role : IdentityRole<Guid>, IAuditable
{
    public Role() => Id = Guid.CreateVersion7();
    public Role(string name) : this() { Name = name; NormalizedName = name.ToUpperInvariant(); }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public static class Roles
{
    public const string User = "User";
    public const string Admin = "Admin";
    public static readonly string[] All = { User, Admin };
}
