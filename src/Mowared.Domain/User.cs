namespace Mowared.Domain;

/// <summary>The AI agent is deliberately absent: it is not a user and holds no role.</summary>
public enum UserRole { SiteEngineer, ProcurementOfficer, Manager }

public sealed class User : TenantEntity
{
    public string Email { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;

    private User() { }

    public User(Guid contractorId, string email, string displayName, UserRole role) : base(contractorId)
    {
        Email = Required(email, "Email").ToLowerInvariant();
        DisplayName = Required(displayName, "Display name");
        Role = role;
    }

    public void Deactivate() => IsActive = false;
}
