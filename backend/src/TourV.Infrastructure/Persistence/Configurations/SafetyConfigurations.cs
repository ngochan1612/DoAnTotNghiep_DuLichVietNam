using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Places;
using TourV.Domain.Safety;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class EmergencyContactConfiguration : IEntityTypeConfiguration<EmergencyContact>
{
    public void Configure(EntityTypeBuilder<EmergencyContact> b)
    {
        b.ToTable("EmergencyContacts", t => t.HasCheckConstraint("CK_EmergencyContacts_Target", "[ContactUserId] IS NOT NULL OR [PhoneNumber] IS NOT NULL"));
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Relation).HasMaxLength(50);
        b.Property(x => x.PhoneNumber).HasMaxLength(20);
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.ContactUserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ContactUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class SosEventConfiguration : IEntityTypeConfiguration<SosEvent>
{
    public void Configure(EntityTypeBuilder<SosEvent> b)
    {
        b.ToTable("SosEvents");
        b.Property(x => x.Status).HasConversion<byte>();
        b.Property(x => x.Message).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.UserId, x.Status });
        b.HasIndex(x => new { x.Status, x.ExpiresAt });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SosLocationConfiguration : IEntityTypeConfiguration<SosLocation>
{
    public void Configure(EntityTypeBuilder<SosLocation> b)
    {
        b.ToTable("SosLocations");
        b.Property(x => x.Location).HasColumnType("geography").IsRequired();
        b.HasIndex(x => new { x.SosEventId, x.RecordedAt });
        b.HasOne<SosEvent>().WithMany().HasForeignKey(x => x.SosEventId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SosAcknowledgementConfiguration : IEntityTypeConfiguration<SosAcknowledgement>
{
    public void Configure(EntityTypeBuilder<SosAcknowledgement> b)
    {
        b.ToTable("SosAcknowledgements");
        b.HasKey(x => new { x.SosEventId, x.UserId });
        b.HasOne<SosEvent>().WithMany().HasForeignKey(x => x.SosEventId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class HotlineConfiguration : IEntityTypeConfiguration<Hotline>
{
    public void Configure(EntityTypeBuilder<Hotline> b)
    {
        b.ToTable("Hotlines");
        b.Property(x => x.Id).ValueGeneratedOnAdd();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Number).HasMaxLength(20).IsRequired();
        b.Property(x => x.Type).HasConversion<byte>();
        b.Property(x => x.SourceUrl).HasMaxLength(500);
        b.HasIndex(x => new { x.Type, x.ProvinceId, x.DisplayOrder });
        b.HasOne<Province>().WithMany().HasForeignKey(x => x.ProvinceId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class HotlineReportConfiguration : IEntityTypeConfiguration<HotlineReport>
{
    public void Configure(EntityTypeBuilder<HotlineReport> b)
    {
        b.ToTable("HotlineReports");
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.Status).HasConversion<byte>();
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasOne<Hotline>().WithMany().HasForeignKey(x => x.HotlineId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class HotlineVersionConfiguration : IEntityTypeConfiguration<HotlineVersion>
{
    public void Configure(EntityTypeBuilder<HotlineVersion> b)
    {
        b.ToTable("HotlineVersion");
        b.Property(x => x.Id).ValueGeneratedNever();
    }
}

public sealed class AiRequestLogConfiguration : IEntityTypeConfiguration<TourV.Domain.Ai.AiRequestLog>
{
    public void Configure(EntityTypeBuilder<TourV.Domain.Ai.AiRequestLog> b)
    {
        b.ToTable("AiRequestLogs");
        b.Property(x => x.Kind).HasMaxLength(30).IsRequired();
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.Error).HasMaxLength(500);
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PriceReportConfiguration : IEntityTypeConfiguration<TourV.Domain.Prices.PriceReport>
{
    public void Configure(EntityTypeBuilder<TourV.Domain.Prices.PriceReport> b)
    {
        b.ToTable("PriceReports", t => t.HasCheckConstraint("CK_PriceReports_Price", "[Price] > 0"));
        b.Property(x => x.ItemType).HasConversion<byte>();
        b.Property(x => x.Status).HasConversion<byte>();
        b.Property(x => x.ItemName).HasMaxLength(TourV.Domain.Prices.PriceReport.ItemNameMaxLength).IsRequired();
        b.Property(x => x.ReceiptImageUrl).HasMaxLength(1000);
        b.Property(x => x.Location).HasColumnType("geography");
        b.Property(x => x.FlagReason).HasMaxLength(300);
        b.Property(x => x.ModerationNote).HasMaxLength(500);
        b.HasIndex(x => new { x.PlaceId, x.ItemType, x.Status, x.PaidAt });
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class SafetyTimerConfiguration : IEntityTypeConfiguration<SafetyTimer>
{
    public void Configure(EntityTypeBuilder<SafetyTimer> b)
    {
        b.ToTable("SafetyTimers");
        b.Property(x => x.Note).HasMaxLength(SafetyTimer.NoteMaxLength).IsRequired();
        b.Property(x => x.Status).HasConversion<byte>();
        b.HasIndex(x => new { x.Status, x.DueAt });
        b.HasIndex(x => new { x.UserId, x.Status });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
