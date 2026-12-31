namespace Mowared.Domain;

public enum ActorType { User, Agent, System }

/// <summary>Who did something. The agent has no User, so it can never be passed where a manager is needed.</summary>
public sealed record Actor
{
    public ActorType Type { get; }
    public User? User { get; }

    private Actor(ActorType type, User? user) => (Type, User) = (type, user);

    public static readonly Actor Agent = new(ActorType.Agent, null);
    public static readonly Actor System = new(ActorType.System, null);
    public static implicit operator Actor(User user) => new(ActorType.User, user);
}

/// <summary>One line of history. Append-only: the database rejects changes and deletes.</summary>
public sealed class AuditEntry : TenantEntity
{
    public ActorType ActorType { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string Action { get; private set; } = null!;
    public string EntityType { get; private set; } = null!;
    public Guid EntityId { get; private set; }
    /// <summary>The purchase this belongs to, if any.</summary>
    public Guid? RequestId { get; private set; }
    public string DataJson { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }

    private AuditEntry() { }

    public AuditEntry(Actor actor, string action, TenantEntity target, string dataJson, DateTimeOffset now)
        : base(target.ContractorId)
    {
        if (actor.User is { } user && user.ContractorId != ContractorId)
            throw new DomainException("The target belongs to a different contractor.");
        ActorType = actor.Type;
        ActorUserId = actor.User?.Id;
        Action = Required(action, "Action");
        EntityType = target.GetType().Name;
        EntityId = target.Id;
        RequestId = (target as IPartOfRequest)?.RequestId;
        DataJson = dataJson;
        OccurredAt = now;
    }
}
