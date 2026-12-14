using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Trips;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

/// <summary>NH03 group expenses (decided 2026-12-06). Deleting the group deletes its expenses and their shares.</summary>
public sealed class GroupExpenseConfiguration : IEntityTypeConfiguration<GroupExpense>
{
    public void Configure(EntityTypeBuilder<GroupExpense> b)
    {
        b.ToTable("GroupExpenses", t => t.HasCheckConstraint("CK_GroupExpenses_Amount", "[Amount] > 0"));
        b.Property(x => x.Title).HasMaxLength(GroupExpense.TitleMaxLength).IsRequired();
        b.Property(x => x.Note).HasMaxLength(GroupExpense.NoteMaxLength);
        b.HasIndex(x => new { x.GroupId, x.SpentOn });
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.PaidById).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Shares).WithOne().HasForeignKey(x => x.ExpenseId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GroupExpenseShareConfiguration : IEntityTypeConfiguration<GroupExpenseShare>
{
    public void Configure(EntityTypeBuilder<GroupExpenseShare> b)
    {
        b.ToTable("GroupExpenseShares", t => t.HasCheckConstraint("CK_GroupExpenseShares_Amount", "[Amount] >= 0"));
        b.HasKey(x => new { x.ExpenseId, x.UserId });
        b.HasIndex(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}
