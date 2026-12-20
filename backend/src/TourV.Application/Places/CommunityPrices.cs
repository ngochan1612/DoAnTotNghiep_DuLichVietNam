using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Prices;

namespace TourV.Application.Places;

public static class CommunityPrices
{
    public const string DemoSuffix = "@demo.tourv.local";

    public static IQueryable<PriceReport> Reports(IAppDbContext db) =>
        db.PriceReports.AsNoTracking().Where(r => !db.Users.Any(u =>
            u.Id == r.UserId && u.Email != null && u.Email.EndsWith(DemoSuffix)));
}
