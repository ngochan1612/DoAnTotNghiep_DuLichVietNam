using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Places;
using TourV.Domain.Trips;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class ItineraryConfiguration : IEntityTypeConfiguration<Itinerary>
{
    public void Configure(EntityTypeBuilder<Itinerary> b)
    {
        b.ToTable("Itineraries", t => t.HasCheckConstraint("CK_Itineraries_Owner", "[OwnerId] IS NOT NULL OR [GroupId] IS NOT NULL"));
        b.Property(x => x.Title).HasMaxLength(Itinerary.TitleMaxLength).IsRequired();
        b.Property(x => x.Source).HasConversion<byte>();
        b.HasIndex(x => x.OwnerId);
        b.HasIndex(x => x.GroupId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Days).WithOne().HasForeignKey(x => x.ItineraryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ItineraryDayConfiguration : IEntityTypeConfiguration<ItineraryDay>
{
    public void Configure(EntityTypeBuilder<ItineraryDay> b)
    {
        b.ToTable("ItineraryDays");
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasIndex(x => new { x.ItineraryId, x.DayNumber }).IsUnique();
        b.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.DayId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ItineraryItemConfiguration : IEntityTypeConfiguration<ItineraryItem>
{
    public void Configure(EntityTypeBuilder<ItineraryItem> b)
    {
        b.ToTable("ItineraryItems");
        b.Property(x => x.Note).HasMaxLength(ItineraryItem.NoteMaxLength);
        b.HasIndex(x => new { x.DayId, x.Order });
        b.HasIndex(x => x.PlaceId);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TripGroupConfiguration : IEntityTypeConfiguration<TripGroup>
{
    public void Configure(EntityTypeBuilder<TripGroup> b)
    {
        b.ToTable("TripGroups");
        b.Property(x => x.Name).HasMaxLength(TripGroup.NameMaxLength).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.MeetupTitle).HasMaxLength(GroupCollaboration.MeetupTitleMaxLength);
        b.Property(x => x.MeetupNote).HasMaxLength(GroupCollaboration.MeetupNoteMaxLength);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.MeetupPlaceId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<Province>().WithMany().HasForeignKey(x => x.ProvinceId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TripGroupMemberConfiguration : IEntityTypeConfiguration<TripGroupMember>
{
    public void Configure(EntityTypeBuilder<TripGroupMember> b)
    {
        b.ToTable("TripGroupMembers");
        b.HasKey(x => new { x.GroupId, x.UserId });
        b.Property(x => x.Role).HasConversion<byte>();
        b.HasIndex(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GroupInviteConfiguration : IEntityTypeConfiguration<GroupInvite>
{
    public void Configure(EntityTypeBuilder<GroupInvite> b)
    {
        b.ToTable("GroupInvites");
        b.Property(x => x.Code).HasMaxLength(GroupInvite.CodeLength).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GroupMemberInviteConfiguration : IEntityTypeConfiguration<GroupMemberInvite>
{
    public void Configure(EntityTypeBuilder<GroupMemberInvite> b)
    {
        b.ToTable("GroupMemberInvites");
        b.Property(x => x.Status).HasConversion<byte>();
        b.HasIndex(x => new { x.GroupId, x.InviteeId }).IsUnique();
        b.HasIndex(x => new { x.InviteeId, x.Status });
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.InviteeId).OnDelete(DeleteBehavior.NoAction);
    }
}
