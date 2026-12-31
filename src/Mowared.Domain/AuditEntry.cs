namespace Mowared.Domain;

public enum ActorType { User, Agent, System }

/// <summary>One line of history. Append-only: the database rejects changes and deletes.</summary>
public sealed class AuditEntry : TenantEntity
{
    public ActorType ActorType { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string Action { get; private set; } = null!;
    public string EntityType { get; private set; } = null!;
    public Guid EntityId { get; private set; }
    public string DataJson { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }

    private AuditEntry() { }

    private AuditEntry(Guid contractorId, ActorType actorType, Guid? userId, string action,
        string entityType, Guid entityId, string dataJson, DateTimeOffset now) : base(contractorId)
    {
        ActorType = actorType;
        ActorUserId = userId;
        Action = Required(action, "Action");
        EntityType = Required(entityType, "Entity type");
        EntityId = entityId;
        DataJson = dataJson;
        OccurredAt = now;
    }

    public static AuditEntry ByUser(User user, string action, TenantEntity target, string dataJson, DateTimeOffset now) =>
        new(user.ContractorId, ActorType.User, user.Id, action, target.GetType().Name, SameTenant(user.ContractorId, target), dataJson, now);

    public static AuditEntry ByAgent(string action, TenantEntity target, string dataJson, DateTimeOffset now) =>
        new(target.ContractorId, ActorType.Agent, null, action, target.GetType().Name, target.Id, dataJson, now);

    public static AuditEntry BySystem(string action, TenantEntity target, string dataJson, DateTimeOffset now) =>
        new(target.ContractorId, ActorType.System, null, action, target.GetType().Name, target.Id, dataJson, now);

    private static Guid SameTenant(Guid contractorId, TenantEntity target) =>
        target.ContractorId == contractorId ? target.Id : throw new DomainException("The target belongs to a different contractor.");
}
