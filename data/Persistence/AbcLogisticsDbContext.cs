using AbcLogistics.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Reflection;

namespace AbcLogistics.Persistence;

public class AbcLogisticsDbContext : DbContext
{
    public AbcLogisticsDbContext(DbContextOptions<AbcLogisticsDbContext> options)
        : base(options)
    {
    }

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<CustomerRequest> CustomerRequests => Set<CustomerRequest>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<ServiceGroup> ServiceGroups => Set<ServiceGroup>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<ApprovalWorkflowVersion> ApprovalWorkflowVersions => Set<ApprovalWorkflowVersion>();
    public DbSet<ApprovalWorkflowStep> ApprovalWorkflowSteps => Set<ApprovalWorkflowStep>();
    public DbSet<ApprovalProcess> ApprovalProcesses => Set<ApprovalProcess>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<ContractService> ContractServices => Set<ContractService>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListLine> PriceListLines => Set<PriceListLine>();
    public DbSet<ProductionPeriod> ProductionPeriods => Set<ProductionPeriod>();
    public DbSet<ProductionVolume> ProductionVolumes => Set<ProductionVolume>();
    public DbSet<PaymentSheet> PaymentSheets => Set<PaymentSheet>();
    public DbSet<PaymentSheetLine> PaymentSheetLines => Set<PaymentSheetLine>();
    public DbSet<Receivable> Receivables => Set<Receivable>();
    public DbSet<EsignSession> EsignSessions => Set<EsignSession>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Tự động load toàn bộ IEntityTypeConfiguration trong assembly Persistence
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }
}
