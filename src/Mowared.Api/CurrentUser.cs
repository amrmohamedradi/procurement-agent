using Mowared.Domain;
using Mowared.Infrastructure;

namespace Mowared.Api;

/// <summary>
/// The signed-in user for this request. Filled only after the cookie has been checked against the
/// database. Until then the contractor is null, and the database shows nothing.
/// </summary>
public sealed class CurrentUser : ITenantContext
{
    private User? _user;

    public Guid? ContractorId { get; private set; }
    public User User => _user ?? throw new InvalidOperationException("Nobody is signed in.");

    /// <summary>Limits the database to one contractor so the user row can be loaded and checked.</summary>
    public void Enter(Guid contractorId) => ContractorId = contractorId;
    public void Confirm(User user) => _user = user;
    public void Clear() => (_user, ContractorId) = (null, null);
}
