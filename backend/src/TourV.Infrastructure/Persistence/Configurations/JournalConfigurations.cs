using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class CollectionConfiguration : IEntityTypeConfiguration<Collection>
{
    public void Configure(EntityTypeBuilder<Collection> b)
    {
        b.ToTable("Collections");
        b.Property(x => x.Name).HasMaxLength(Collection.NameMaxLength).IsRequired();
        b.Property(x => x.Description).HasMaxLength(Collection.DescriptionMaxLength);
        b.HasIndex(x => x.OwnerId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Places).WithOne().HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CollectionPlaceConfiguration : IEntityTypeConfiguration<CollectionPlace>
{
    public void Configure(EntityTypeBuilder<CollectionPlace> b)
    {
        b.ToTable("CollectionPlaces");
        b.HasKey(x => new { x.CollectionId, x.PlaceId });
        b.Property(x => x.Note).HasMaxLength(CollectionPlace.NoteMaxLength);
        b.HasIndex(x => x.PlaceId);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CheckInConfiguration : IEntityTypeConfiguration<CheckIn>
{
    public void Configure(EntityTypeBuilder<CheckIn> b)
    {
        b.ToTable("CheckIns");
        b.Property(x => x.Location).HasColumnType("geography").IsRequired();
        b.Property(x => x.Visibility).HasConversion<byte>();
        b.Property(x => x.Note).HasMaxLength(CheckIn.NoteMaxLength);
        // Business rule: at most one check-in per user, place and day (Vietnam time).
        b.HasIndex(x => new { x.UserId, x.PlaceId, x.LocalDate }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.CheckedInAt });
        b.HasIndex(x => new { x.PlaceId, x.CheckedInAt });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Cascade);
    }
}
