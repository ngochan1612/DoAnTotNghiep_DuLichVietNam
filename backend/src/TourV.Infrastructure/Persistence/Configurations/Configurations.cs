using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Places;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        b.Property(u => u.AvatarUrl).HasMaxLength(500);
        b.Property(u => u.Bio).HasMaxLength(500);
        b.Property(u => u.SearchName).HasMaxLength(100).IsRequired();
        b.HasIndex(u => u.SearchName);
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(t => t.TokenHash).IsUnique();
        b.HasIndex(t => new { t.UserId, t.RevokedAt });
        b.HasOne(t => t.User).WithMany(u => u.RefreshTokens).HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EmailOtpConfiguration : IEntityTypeConfiguration<EmailOtp>
{
    public void Configure(EntityTypeBuilder<EmailOtp> b)
    {
        b.ToTable("EmailOtps");
        b.Property(o => o.CodeHash).HasMaxLength(64).IsRequired();
        b.HasIndex(o => new { o.UserId, o.Purpose });
        b.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AccountWarningConfiguration : IEntityTypeConfiguration<AccountWarning>
{
    public void Configure(EntityTypeBuilder<AccountWarning> b)
    {
        b.ToTable("AccountWarnings");
        b.Property(w => w.Reason).HasConversion<byte>();
        b.Property(w => w.Note).HasMaxLength(AccountWarning.NoteMaxLength);
        b.HasIndex(w => new { w.UserId, w.CreatedAt });
        b.HasOne<User>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProvinceConfiguration : IEntityTypeConfiguration<Province>
{
    public void Configure(EntityTypeBuilder<Province> b)
    {
        b.ToTable("Provinces");
        b.Property(p => p.Id).ValueGeneratedNever(); // ids come from data/seed/provinces.json
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Code).HasMaxLength(10).IsRequired();
        b.HasIndex(p => p.Code).IsUnique();
        b.Property(p => p.Boundary).HasColumnType("geography");
    }
}

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories");
        b.Property(c => c.Id).ValueGeneratedNever(); // ids come from data/seed/categories.json
        b.Property(c => c.Name).HasMaxLength(100).IsRequired();
        b.Property(c => c.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(c => c.Code).IsUnique();
    }
}

public sealed class PlaceConfiguration : IEntityTypeConfiguration<Place>
{
    public void Configure(EntityTypeBuilder<Place> b)
    {
        b.ToTable("Places");
        b.Property(p => p.Name).HasMaxLength(Place.NameMaxLength).IsRequired();
        b.Property(p => p.SearchName).HasMaxLength(Place.NameMaxLength).IsRequired();
        b.Property(p => p.SearchAliases).HasMaxLength(Place.SearchAliasesMaxLength);
        b.Property(p => p.Description).HasMaxLength(Place.DescriptionMaxLength);
        b.Property(p => p.Address).HasMaxLength(Place.AddressMaxLength);
        b.Property(p => p.SearchAddress).HasMaxLength(Place.AddressMaxLength);
        b.Property(p => p.Location).HasColumnType("geography").IsRequired();
        b.Property(p => p.OpeningHours).HasMaxLength(2000);
        b.Property(p => p.OpeningHoursText).HasMaxLength(500);
        b.Property(p => p.OsmId).HasMaxLength(40);
        b.Property(p => p.Phone).HasMaxLength(50);
        b.Property(p => p.ModerationNote).HasMaxLength(500);
        b.Property(p => p.Status).HasConversion<byte>();
        b.Property(p => p.Source).HasConversion<byte>();
        b.Property(p => p.CoverImageUrl).HasMaxLength(1000);
        b.Property(p => p.CoverAttribution).HasMaxLength(200);
        b.Property(p => p.CoverSourceUrl).HasMaxLength(1000);

        b.HasIndex(p => p.OsmId).IsUnique().HasFilter("[OsmId] IS NOT NULL");
        b.HasIndex(p => new { p.Status, p.IsDeleted, p.ProvinceId, p.CategoryId });
        b.HasIndex(p => p.SearchName);
        b.HasIndex(p => p.CreatedByUserId);

        b.HasOne(p => p.Province).WithMany().HasForeignKey(p => p.ProvinceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(p => p.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(p => p.Images).WithOne().HasForeignKey(i => i.PlaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(p => p.Tags).WithOne().HasForeignKey(t => t.PlaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PlaceImageConfiguration : IEntityTypeConfiguration<PlaceImage>
{
    public void Configure(EntityTypeBuilder<PlaceImage> b)
    {
        b.ToTable("PlaceImages");
        b.Property(i => i.Url).HasMaxLength(1000).IsRequired();
        b.Property(i => i.Attribution).HasMaxLength(200);
        b.Property(i => i.SourceUrl).HasMaxLength(1000);
        b.HasIndex(i => new { i.PlaceId, i.DisplayOrder });
    }
}

public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> b)
    {
        b.ToTable("Tags");
        b.Property(t => t.Id).ValueGeneratedNever(); // ids come from data/seed/tags.json
        b.Property(t => t.Code).HasMaxLength(50).IsRequired();
        b.Property(t => t.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(t => t.Code).IsUnique();
    }
}

public sealed class PlaceTagConfiguration : IEntityTypeConfiguration<PlaceTag>
{
    public void Configure(EntityTypeBuilder<PlaceTag> b)
    {
        b.ToTable("PlaceTags");
        b.HasKey(t => new { t.PlaceId, t.TagId });
        b.HasOne(t => t.Tag).WithMany().HasForeignKey(t => t.TagId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(t => t.TagId);
    }
}

public sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> b)
    {
        b.ToTable("Reviews", t => t.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));
        b.Property(r => r.Content).HasMaxLength(Review.ContentMaxLength);
        // Business rule: one review per user per place (editable).
        b.HasIndex(r => new { r.UserId, r.PlaceId }).IsUnique();
        b.HasIndex(r => new { r.PlaceId, r.CreatedAt });
        b.HasOne(r => r.Place).WithMany().HasForeignKey(r => r.PlaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PlaceInfoReportConfiguration : IEntityTypeConfiguration<PlaceInfoReport>
{
    public void Configure(EntityTypeBuilder<PlaceInfoReport> b)
    {
        b.ToTable("PlaceInfoReports");
        b.Property(r => r.Field).HasConversion<byte>();
        b.Property(r => r.Status).HasConversion<byte>();
        b.Property(r => r.Details).HasMaxLength(PlaceInfoReport.DetailsMaxLength);
        b.HasIndex(r => new { r.Status, r.CreatedAt });
        b.HasIndex(r => new { r.PlaceId, r.UserId, r.Field });
        b.HasOne<Place>().WithMany().HasForeignKey(r => r.PlaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
