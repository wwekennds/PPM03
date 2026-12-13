using Microsoft.EntityFrameworkCore;

namespace PPM03;

internal sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<MeasurementEntity> Measurements => Set<MeasurementEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(user => user.Id);
            entity.HasIndex(user => user.Username).IsUnique();
            entity.Property(user => user.Username).HasMaxLength(50).IsRequired();
            entity.Property(user => user.PasswordSalt).HasColumnType("varbinary(16)").IsRequired();
            entity.Property(user => user.PasswordHash).HasColumnType("varbinary(32)").IsRequired();
            entity.Property(user => user.CreatedAt)
                .HasColumnType("datetime2(0)")
                .HasDefaultValueSql("SYSUTCDATETIME()");
            entity.Property(user => user.LastLogin).HasColumnType("datetime2(0)");
        });

        modelBuilder.Entity<MeasurementEntity>(entity =>
        {
            entity.ToTable("Measurements", table =>
                table.HasCheckConstraint("CK_Measurements_AttributesJson", "ISJSON(AttributesJson) = 1"));
            entity.HasKey(measurement => measurement.Id);
            entity.HasIndex(measurement => measurement.SourceFile).IsUnique();
            entity.HasIndex(measurement => new
            {
                measurement.Node,
                measurement.EquipmentSubtype,
                measurement.MeasuredAt
            });
            entity.Property(measurement => measurement.Node).HasMaxLength(200).IsRequired();
            entity.Property(measurement => measurement.EquipmentSubtype).HasMaxLength(200).IsRequired();
            entity.Property(measurement => measurement.MeasuredAt).HasColumnType("datetimeoffset(0)");
            entity.Property(measurement => measurement.AttributesJson).HasColumnType("nvarchar(max)").IsRequired();
            entity.Property(measurement => measurement.SourceFile).HasMaxLength(260).IsRequired();
        });
    }
}

internal sealed class UserEntity
{
    public int Id { get; set; }
    public required string Username { get; set; }
    public required byte[] PasswordSalt { get; set; }
    public required byte[] PasswordHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLogin { get; set; }
}

internal sealed class MeasurementEntity
{
    public int Id { get; set; }
    public required string Node { get; set; }
    public required string EquipmentSubtype { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public required string AttributesJson { get; set; }
    public required string SourceFile { get; set; }
}
