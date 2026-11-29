namespace Sms.Domain.Common;

/// <summary>
/// Server topology selected for an installation in the Super Admin control plane.
/// </summary>
public enum TopologyMode
{
    Standalone = 0,
    CloudOnly = 1,
    LocalOnly = 2,
    Hybrid = 3
}

/// <summary>
/// Base entity carrying mandatory scope, optimistic version, and multi-node sync metadata.
/// Uses time-ordered UUIDv7 keys so B-tree indexes stay sequential without cross-node serial clashes.
/// </summary>
public abstract class AuditableSyncEntity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
    public Guid InstitutionId { get; protected set; }
    public Guid? BranchId { get; protected set; }
    public Guid? WingId { get; protected set; }
    public long RowVersion { get; protected set; } = 1;
    public Guid OriginNodeId { get; protected set; }
    public DateTimeOffset CreatedAt { get; protected set; }
    public Guid? CreatedBy { get; protected set; }
    public DateTimeOffset UpdatedAt { get; protected set; }
    public Guid? UpdatedBy { get; protected set; }

    protected AuditableSyncEntity()
    {
    }

    protected AuditableSyncEntity(
        Guid institutionId,
        Guid originNodeId,
        DateTimeOffset nowUtc,
        Guid? branchId = null,
        Guid? wingId = null,
        Guid? actorUserId = null)
    {
        if (institutionId == Guid.Empty)
            throw new ArgumentException("Institution ID is required on every entity.", nameof(institutionId));
        if (originNodeId == Guid.Empty)
            throw new ArgumentException("Origin node ID is required for sync lineage.", nameof(originNodeId));

        Id = Guid.CreateVersion7();
        InstitutionId = institutionId;
        BranchId = branchId;
        WingId = wingId;
        OriginNodeId = originNodeId;
        RowVersion = 1;
        CreatedAt = nowUtc.ToUniversalTime();
        UpdatedAt = CreatedAt;
        CreatedBy = actorUserId;
        UpdatedBy = actorUserId;
    }

    public void MarkModified(DateTimeOffset nowUtc, Guid? actorUserId = null)
    {
        RowVersion++;
        UpdatedAt = nowUtc.ToUniversalTime();
        UpdatedBy = actorUserId;
    }
}
