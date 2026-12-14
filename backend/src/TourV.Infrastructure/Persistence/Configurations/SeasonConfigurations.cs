using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Places;
using TourV.Domain.Seasons;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class SeasonConfiguration : IEntityTypeConfiguration<Season>
{
    public void Configure(EntityTypeBuilder<Season> b)
    {
        b.ToTable("Seasons", t =>
        {
            t.HasCheckConstraint("CK_Seasons_StartMonth", "[StartMonth] BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_Seasons_EndMonth", "[EndMonth] BETWEEN 1 AND 12");
        });
        b.Property(x => x.Name).HasMaxLength(Season.NameMaxLength).IsRequired();
        b.Property(x => x.Kind).HasConversion<byte>();
        b.Property(x => x.Description).HasMaxLength(Season.DescriptionMaxLength);
        b.Property(x => x.Tips).HasMaxLength(Season.TipsMaxLength);
        b.Property(x => x.CoverImageUrl).HasMaxLength(500);
        b.Property(x => x.SourceUrl).HasMaxLength(500);
        b.Property(x => x.SourceNote).HasMaxLength(300);
        b.HasIndex(x => new { x.ProvinceId, x.IsActive });
        b.HasOne(x => x.Province).WithMany().HasForeignKey(x => x.ProvinceId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Places).WithOne().HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SeasonPlaceConfiguration : IEntityTypeConfiguration<SeasonPlace>
{
    public void Configure(EntityTypeBuilder<SeasonPlace> b)
    {
        b.ToTable("SeasonPlaces");
        b.HasKey(x => new { x.SeasonId, x.PlaceId });
        b.HasIndex(x => x.PlaceId);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SeasonReportConfiguration : IEntityTypeConfiguration<SeasonReport>
{
    public void Configure(EntityTypeBuilder<SeasonReport> b)
    {
        b.ToTable("SeasonReports");
        b.Property(x => x.Status).HasConversion<byte>();
        b.Property(x => x.Note).HasMaxLength(SeasonReport.NoteMaxLength);
        b.Property(x => x.ImageUrl).HasMaxLength(500);
        b.HasIndex(x => new { x.SeasonId, x.ObservedOn });
        b.HasOne<Season>().WithMany().HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SeasonSubscriptionConfiguration : IEntityTypeConfiguration<SeasonSubscription>
{
    public void Configure(EntityTypeBuilder<SeasonSubscription> b)
    {
        b.ToTable("SeasonSubscriptions");
        b.HasKey(x => new { x.UserId, x.SeasonId });
        b.HasIndex(x => x.SeasonId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Season>().WithMany().HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Cascade);
    }
}
