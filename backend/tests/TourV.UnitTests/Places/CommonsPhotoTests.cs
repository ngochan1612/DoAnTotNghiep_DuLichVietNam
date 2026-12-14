using FluentAssertions;
using TourV.Infrastructure.Osm;

namespace TourV.UnitTests.Places;

/// <summary>Photos of places found on Wikimedia Commons: only files taken nearby whose title names the place.</summary>
public class CommonsPhotoTests
{
    private static readonly string[] JeanneDArc = ["Nhà thờ Thánh Jeanne d'Arc", "nha tho nga sau", "church of st joan of arc"];

    [Theory]
    [InlineData("Saint Jeanne d'Arc (Joan of Arc) Roman Catholic Church (10018210985).jpg")]
    [InlineData("Nha tho Thanh nu Jeanne d Arc, phuong 9,Quận 5, TPHCM, Việt Nam,24-07-16-Dyt - panoramio.jpg")]
    [InlineData("File:Nhà thờ Ngã Sáu nhìn từ xa.JPG")]
    public void Titles_naming_the_place_match(string file) =>
        CommonsPhotoFinder.FileMatches(file, JeanneDArc, "TP. Hồ Chí Minh").Should().BeTrue();

    [Theory]
    [InlineData("Thống Nhất Stadium.JPG")]
    [InlineData("Hung vuong street, phường 8, Quận 5, TPHCM, Việt Nam - panoramio.jpg")]
    [InlineData("Nhà thờ Đức Bà Sài Gòn.jpg")] // another church: "nhà thờ" alone says nothing
    public void Other_titles_do_not_match(string file) =>
        CommonsPhotoFinder.FileMatches(file, JeanneDArc, "TP. Hồ Chí Minh").Should().BeFalse();

    [Fact]
    public void Shared_place_and_province_words_are_not_enough()
    {
        // Seen while testing: "an", "Hà Nội" in common, but it is another building.
        CommonsPhotoFinder.FileMatches("Ủy ban an toàn giao thông quốc gia - Hà Nội.jpg", ["Bảo tàng Công an Hà Nội"], "Hà Nội")
            .Should().BeFalse();
        CommonsPhotoFinder.FileMatches("Bảo tàng Công an Hà Nội - mặt tiền.jpg", ["Bảo tàng Công an Hà Nội"], "Hà Nội")
            .Should().BeTrue();
    }

    [Fact]
    public void A_place_that_says_its_kind_needs_a_photo_of_that_kind()
    {
        // Seen in the dry run: the museum got photos of the market and the church of the same town.
        string[] museum = ["Bảo Tàng Sapa", "sa pa museum"];
        CommonsPhotoFinder.FileMatches("Market in Sa Pa.jpg", museum, "Lào Cai").Should().BeFalse();
        CommonsPhotoFinder.FileMatches("Sa Pa Church.jpg", museum, "Lào Cai").Should().BeFalse();
        CommonsPhotoFinder.FileMatches("Sa Pa Museum, Lào Cai.jpg", museum, "Lào Cai").Should().BeTrue();
    }

    [Fact]
    public void Street_photos_do_not_match_the_place_named_after_the_street()
    {
        CommonsPhotoFinder.FileMatches("Đường Xuân Hương, Đà Lạt.jpg", ["Hồ Xuân Hương"], "Lâm Đồng").Should().BeFalse();
        CommonsPhotoFinder.FileMatches("Hồ Xuân Hương buổi sáng.jpg", ["Hồ Xuân Hương"], "Lâm Đồng").Should().BeTrue();
    }

    [Fact]
    public void Short_names_need_the_whole_name_and_generic_names_never_match()
    {
        CommonsPhotoFinder.FileMatches("Cầu Rồng về đêm.jpg", ["Cầu Rồng"], "Đà Nẵng").Should().BeTrue();
        CommonsPhotoFinder.FileMatches("Rồng đá chùa Linh Ứng.jpg", ["Cầu Rồng"], "Đà Nẵng").Should().BeFalse();
        CommonsPhotoFinder.FileMatches("Nhà thờ Đức Bà.jpg", ["Nhà thờ"], null).Should().BeFalse();
    }

    private static CommonsPhotoFinder.PlaceQuery Place(string key, double lat, double lng) =>
        new(key, JeanneDArc, "TP. Hồ Chí Minh", lat, lng);

    private static CommonsPhotoFinder.GeoFile File(string title, double lat, double lng) => new(title, lat, lng, 0);

    [Fact]
    public void Area_match_keeps_up_to_three_nearby_photos_nearest_first()
    {
        var church = Place("way/39619627", 10.75704, 106.66737);
        CommonsPhotoFinder.GeoFile[] files =
        [
            File("File:Nha tho Thanh nu Jeanne d Arc - panoramio.jpg", 10.75750, 106.66737), // ~50 m
            File("File:Saint Jeanne d'Arc (Joan of Arc) Roman Catholic Church.jpg", 10.75720, 106.66737), // ~18 m
            File("File:Jeanne d'Arc church map.png", 10.75704, 106.66737), // a map, not a photo
            File("File:Jeanne d'Arc church far away.jpg", 10.76000, 106.66737), // ~330 m
            File("File:Nhà thờ Ngã Sáu.jpg", 10.75780, 106.66737), // ~85 m
            File("File:Nhà thờ Ngã Sáu 2.jpg", 10.75790, 106.66737), // ~95 m, fourth
        ];

        var resolved = CommonsPhotoFinder.MatchArea(10.75704, 106.66737, files, [church], church.Key);

        resolved.Should().ContainSingle();
        resolved[0].Files.Should().Equal(
            "Saint Jeanne d'Arc (Joan of Arc) Roman Catholic Church.jpg", "Nha tho Thanh nu Jeanne d Arc - panoramio.jpg", "Nhà thờ Ngã Sáu.jpg");
    }

    [Fact]
    public void Area_match_resolves_nearby_places_and_leaves_far_ones_for_their_own_search()
    {
        var center = Place("a", 10.75704, 106.66737);
        var near = Place("b", 10.80000, 106.66737); // ~4.8 km: inside the 10 km area
        var far = Place("c", 10.86000, 106.66737); // ~11.5 km

        var resolved = CommonsPhotoFinder.MatchArea(10.75704, 106.66737, [], [center, near, far], "a");

        resolved.Select(r => r.Key).Should().Equal("a", "b");
        resolved.Should().OnlyContain(r => r.Files.Count == 0);
    }

    [Fact]
    public void Large_natural_places_take_photos_up_to_one_km_away()
    {
        CommonsPhotoFinder.GeoFile[] files = [File("File:Hồ Tuyền Lâm nhìn từ đồi.jpg", 11.8960, 108.4330)]; // ~670 m
        var lake = new CommonsPhotoFinder.PlaceQuery("way/1", ["Hồ Tuyền Lâm"], "Lâm Đồng", 11.9020, 108.4330, Wide: true);
        var asBuilding = lake with { Key = "way/2", Wide = false };

        var resolved = CommonsPhotoFinder.MatchArea(11.9020, 108.4330, files, [lake, asBuilding], "way/1");

        resolved.Should().BeEquivalentTo(new (string, string[])[]
        {
            ("way/1", ["Hồ Tuyền Lâm nhìn từ đồi.jpg"]), ("way/2", []),
        });
    }
}
