using System.Linq.Expressions;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mowared.Domain;

namespace Mowared.Infrastructure;

/// <summary>Who the current request belongs to. Null means "nobody", which sees and saves nothing.</summary>
public interface ITenantContext
{
    Guid? ContractorId { get; }
}

public sealed class MowaredDbContext(DbContextOptions<MowaredDbContext> options, ITenantContext tenant) : DbContext(options), IDataProtectionKeyContext
{
    internal Guid? CurrentContractorId => tenant.ContractorId;

    public DbSet<Contractor> Contractors => Set<Contractor>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SupplierMaterial> SupplierMaterials => Set<SupplierMaterial>();
    public DbSet<MaterialRequest> MaterialRequests => Set<MaterialRequest>();
    public DbSet<Rfq> Rfqs => Set<Rfq>();
    public DbSet<SupplierMessage> SupplierMessages => Set<SupplierMessage>();
    public DbSet<MessageFile> MessageFiles => Set<MessageFile>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<PurchaseDraft> PurchaseDrafts => Set<PurchaseDraft>();
    public DbSet<Decision> Decisions => Set<Decision>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>The keys that protect the sign-in cookie. They belong to the app, not to a contractor.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
        builder.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Contractor>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasQueryFilter(x => x.Id == CurrentContractorId);
        });

        Tenant<User>(builder, e => e.HasIndex(x => x.Email).IsUnique());
        Tenant<Site>(builder);
        Tenant<Material>(builder, e => e.HasIndex(x => new { x.ContractorId, x.Code }).IsUnique());
        Tenant<Supplier>(builder);

        Tenant<SupplierMaterial>(builder, e =>
        {
            e.HasIndex(x => new { x.ContractorId, x.SupplierId, x.MaterialId }).IsUnique();
            References<SupplierMaterial, Supplier>(e, x => new { x.ContractorId, x.SupplierId });
            References<SupplierMaterial, Material>(e, x => new { x.ContractorId, x.MaterialId });
        });

        Tenant<MaterialRequest>(builder, e =>
        {
            References<MaterialRequest, Site>(e, x => new { x.ContractorId, x.SiteId });
            References<MaterialRequest, Material>(e, x => new { x.ContractorId, x.MaterialId });
            References<MaterialRequest, User>(e, x => new { x.ContractorId, x.RequestedByUserId });
        });

        Tenant<Rfq>(builder, e =>
        {
            e.HasIndex(x => new { x.ContractorId, x.RequestId, x.SupplierId, x.Round }).IsUnique();
            References<Rfq, MaterialRequest>(e, x => new { x.ContractorId, x.RequestId });
            References<Rfq, Supplier>(e, x => new { x.ContractorId, x.SupplierId });
        });

        // From here each foreign key also carries RequestId, so a draft, decision and order
        // can only ever be about the same request as the quote they came from.
        Tenant<SupplierMessage>(builder, e =>
        {
            e.Property(x => x.Text).HasMaxLength(SupplierMessage.MaxLength);
            e.ToTable(t => t.HasCheckConstraint("ck_supplier_messages_not_empty", "has_file OR text <> ''"));
            e.HasOne<Rfq>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.RfqId, x.RequestId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        // In its own table, so loading messages never loads megabytes of pictures.
        Tenant<MessageFile>(builder, e =>
        {
            e.HasIndex(x => x.MessageId).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(50);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_message_files_type", "content_type IN ('image/jpeg', 'image/png', 'image/webp', 'application/pdf')");
                t.HasCheckConstraint("ck_message_files_size", $"octet_length(content) BETWEEN 1 AND {MessageFile.MaxBytes}");
            });
            References<MessageFile, SupplierMessage>(e, x => new { x.ContractorId, x.MessageId });
        });

        Tenant<Quote>(builder, e =>
        {
            e.Property(x => x.RecordedBy).HasDefaultValue(ActorType.User).HasSentinel((ActorType)(-1));
            e.ToTable(t => t.HasCheckConstraint("ck_quotes_automatic_needs_message", "recorded_by = 'User' OR message_id IS NOT NULL"));
            // The key includes the RFQ, so a quote cannot point at another supplier's message.
            e.HasOne<SupplierMessage>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.MessageId, x.RfqId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RfqId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ComplexProperty(x => x.Terms, terms => terms.Property(x => x.Currency).HasMaxLength(3));
            e.HasOne<Rfq>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.RfqId, x.RequestId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        Tenant<PurchaseDraft>(builder, e =>
        {
            e.ToTable(t => t.HasCheckConstraint("ck_purchase_drafts_total",
                "goods_before_vat > 0 AND vat >= 0 AND delivery >= 0 AND total = goods_before_vat + vat + delivery"));
            e.HasOne<Quote>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.QuoteId, x.RequestId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        Tenant<Decision>(builder, e =>
        {
            e.HasIndex(x => x.DraftId).IsUnique(); // one decision per draft, even if two managers click at once
            References<Decision, User>(e, x => new { x.ContractorId, x.DecidedByUserId });
            e.HasOne<PurchaseDraft>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.DraftId, x.RequestId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        Tenant<PurchaseOrder>(builder, e =>
        {
            e.HasIndex(x => x.RequestId).IsUnique(); // a request is bought once
            e.HasIndex(x => x.DecisionId).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_purchase_orders_approved", "decision_kind = 'Approved'"));
            e.HasOne<Decision>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.DecisionId, x.DraftId, x.RequestId, x.DecisionKind })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.DraftId, x.RequestId, x.Kind })
                .OnDelete(DeleteBehavior.Restrict);
        });

        Tenant<Delivery>(builder, e =>
        {
            e.HasIndex(x => x.OrderId).IsUnique();
            References<Delivery, User>(e, x => new { x.ContractorId, x.RecordedByUserId });
            e.HasOne<PurchaseOrder>().WithMany()
                .HasForeignKey(x => new { x.ContractorId, x.OrderId, x.RequestId })
                .HasPrincipalKey(x => new { x.ContractorId, x.Id, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        Tenant<AuditEntry>(builder, e =>
        {
            e.HasIndex(x => new { x.ContractorId, x.RequestId, x.OccurredAt });
            References<AuditEntry, MaterialRequest>(e, x => new { x.ContractorId, x.RequestId });
            e.Property(x => x.DataJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.ContractorId, x.EntityId, x.OccurredAt });
            e.ToTable(t => t.HasCheckConstraint("ck_audit_entries_actor", "(actor_type = 'User') = (actor_user_id IS NOT NULL)"));
            References<AuditEntry, User>(e, x => new { x.ContractorId, x.ActorUserId });
        });
    }

    private void Tenant<T>(ModelBuilder builder, Action<EntityTypeBuilder<T>>? configure = null) where T : TenantEntity
    {
        var e = builder.Entity<T>();
        e.Property(x => x.Id).ValueGeneratedNever();
        // Adds "AND contractor_id = ..." to every UPDATE and DELETE, so knowing an id is not enough.
        e.Property(x => x.ContractorId).IsConcurrencyToken();
        e.HasAlternateKey(x => new { x.ContractorId, x.Id });
        e.HasOne<Contractor>().WithMany().HasForeignKey(x => x.ContractorId).OnDelete(DeleteBehavior.Restrict);
        e.HasQueryFilter(x => x.ContractorId == CurrentContractorId);
        configure?.Invoke(e);
    }

    private static void References<TFrom, TTo>(EntityTypeBuilder<TFrom> e, Expression<Func<TFrom, object?>> foreignKey)
        where TFrom : TenantEntity where TTo : TenantEntity =>
        e.HasOne<TTo>().WithMany()
            .HasForeignKey(foreignKey)
            .HasPrincipalKey(x => new { x.ContractorId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RejectOtherTenants();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RejectOtherTenants();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void RejectOtherTenants()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry is { Entity: DataProtectionKey, State: EntityState.Added }) continue; // the app's own, and only new ones
            var owner = entry.Entity switch
            {
                TenantEntity row => row.ContractorId,
                Contractor contractor => contractor.Id,
                _ => (Guid?)null,
            };
            if (owner is null || owner != CurrentContractorId)
                throw new InvalidOperationException($"Blocked a write to {entry.Metadata.ClrType.Name} outside the current contractor.");
        }
    }
}
