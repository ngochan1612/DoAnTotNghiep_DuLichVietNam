using TourV.Application.Safety;
using TourV.Domain.Safety;

namespace TourV.UnitTests.Safety;

public class HotlinePublicationTests
{
    [Fact]
    public void Reviewed_traffic_entry_is_bound_to_number_region_name_and_source()
    {
        var h = new Hotline { ProvinceId = 4, Type = HotlineType.Other,
            Name = "Đường dây nóng Cảnh sát giao thông Cao Bằng", Number = "0702811111",
            SourceUrl = "https://csgt.bocongan.gov.vn/duong-day-nong" };
        var item = HotlinePublication.PublicEntry(h, "Cao Bằng");
        Assert.Equal(new DateOnly(2026, 12, 20), item?.SourceCheckedOn);
        h.ProvinceId = 20;
        Assert.Null(HotlinePublication.PublicEntry(h, null));
        h.ProvinceId = 4;
        h.Number = "0000";
        Assert.Null(HotlinePublication.PublicEntry(h, null));
        h.Number = "0702811111";
        h.SourceUrl = null;
        Assert.Null(HotlinePublication.PublicEntry(h, null));
    }
}
