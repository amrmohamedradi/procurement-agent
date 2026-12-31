namespace Mowared.Domain;

/// <summary>The AI agent is deliberately absent: it is not a user and holds no role.</summary>
public enum UserRole { SiteEngineer, ProcurementOfficer, Manager }

public sealed class User : TenantEntity
{
    public string Email { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Null until a password is set, and then the user cannot sign in.</summary>
    public string? PasswordHash { get; private set; }

    /// <summary>Copied into each sign-in cookie. Changing it ends every open session of this user.</summary>
    public Guid SecurityStamp { get; private set; } = Guid.NewGuid();

    private User() { }

    public User(Guid contractorId, string email, string displayName, UserRole role) : base(contractorId)
    {
        Email = Required(email, "Email").ToLowerInvariant();
        DisplayName = Required(displayName, "Display name");
        Role = Defined(role, "Role");
    }

    public void SetPasswordHash(string hash)
    {
        PasswordHash = Required(hash, "Password hash");
        SecurityStamp = Guid.NewGuid();
    }

    /// <summary>Signs the user out on every device.</summary>
    public void EndSessions() => SecurityStamp = Guid.NewGuid();

    public void Deactivate()
    {
        IsActive = false;
        SecurityStamp = Guid.NewGuid();
    }
}
