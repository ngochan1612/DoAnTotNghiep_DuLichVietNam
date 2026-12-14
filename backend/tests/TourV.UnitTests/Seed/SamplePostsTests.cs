using System.Text.Json;
using FluentAssertions;
using TourV.Domain.Social;
using TourV.Infrastructure.Seed;

namespace TourV.UnitTests.Seed;

/// <summary>data/seed/sample-posts.json follows the post rules and credits every Commons photo.</summary>
public class SamplePostsTests
{
    private static string SeedDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "data", "seed");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("data/seed not found");
    }

    private static readonly SamplePostsFile File = SamplePostsFile.Parse(System.IO.File.ReadAllText(Path.Combine(SeedDir(), SamplePostsFile.FileName)));

    private static readonly HashSet<string> TagCodes = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(SeedDir(), "tags.json")))
        .RootElement.GetProperty("tags").EnumerateArray().Select(t => t.GetProperty("code").GetString()!).ToHashSet();

    [Fact]
    public void Every_user_has_at_least_three_known_interests_and_a_unique_user_name()
    {
        File.Users.Should().NotBeEmpty();
        File.Users.Select(u => u.UserName).Should().OnlyHaveUniqueItems();
        File.Users.Should().OnlyContain(u => u.Interests.Distinct().Count() >= 3 && u.Interests.All(TagCodes.Contains));
    }

    [Fact]
    public void Every_post_has_a_known_author_one_to_ten_places_and_at_most_ten_known_photos()
    {
        var users = File.Users.Select(u => u.UserName).ToHashSet();
        var photos = File.Photos.Select(p => p.Key).ToHashSet();
        File.Posts.Should().OnlyContain(p => users.Contains(p.Author));
        File.Posts.Should().OnlyContain(p => p.Places.Count >= Post.MinPlaces && p.Places.Count <= Post.MaxPlaces);
        File.Posts.Should().OnlyContain(p => p.Photos.Count <= Post.MaxImages && p.Photos.All(photos.Contains));
        File.PlacePhotos.Should().OnlyContain(p => photos.Contains(p.Photo));
        File.Posts.Where(p => p.Video is not null).Should().OnlyContain(p => p.Video!.DurationSeconds <= 60);
    }

    [Fact]
    public void Every_photo_is_from_commons_with_its_author_and_an_open_licence()
    {
        File.Photos.Select(p => p.Key).Should().OnlyHaveUniqueItems();
        File.Photos.Should().OnlyContain(p => p.Author.Length > 0 && p.Width > 0 && p.Height > 0);
        File.Photos.Should().OnlyContain(p => p.License == "Public domain" || p.License == "CC0" || p.License.StartsWith("CC BY"));
        File.Photos.Should().OnlyContain(p => SamplePostsFile.ImageUrl(p).StartsWith("https://commons.wikimedia.org/wiki/Special:FilePath/"));
    }

    [Fact]
    public void Post_text_carries_its_hashtags_and_the_credit_of_its_photos()
    {
        var photo = new SamplePostsFile.Photo("pho", "Pho.jpg", 800, 600, "Kham Tran", "CC BY 3.0");
        var post = new SamplePostsFile.SamplePost("a", [new("cho ben thanh", 79)], "Phở ngon.", ["phobo", "tphcm"], null, ["pho"], null);

        var text = SamplePostsFile.Content(post, new Dictionary<string, SamplePostsFile.Photo> { ["pho"] = photo });

        text.Should().Be("Phở ngon.\n\n#phobo #tphcm\n\nẢnh: Kham Tran · CC BY 3.0 · Wikimedia Commons");
        HashtagParser.Parse(text).Select(h => h.Key).Should().Equal("phobo", "tphcm");
    }

    [Fact]
    public void A_post_waits_until_its_video_placeholder_is_a_real_url()
    {
        var post = new SamplePostsFile.SamplePost("a", [], "x", [], null, [], new("[Dan URL video]", 18, 720, 1280));
        SamplePostsFile.IsReady(post).Should().BeFalse();
        SamplePostsFile.IsReady(post with { Video = post.Video! with { Url = "https://res.cloudinary.com/demo/video/upload/a.mp4" } }).Should().BeTrue();
        SamplePostsFile.IsReady(post with { Video = null }).Should().BeTrue();
        File.Posts.Count(SamplePostsFile.IsReady).Should().BeGreaterThan(0);
    }

    [Fact]
    public void Sample_videos_are_short_commons_clips_with_an_open_licence_and_a_credit_in_the_post()
    {
        var videos = File.Posts.Where(p => p.Video is not null).ToList();
        videos.Count.Should().BeInRange(3, 5);
        foreach (var post in videos)
        {
            var v = post.Video!;
            SamplePostsFile.IsReady(post).Should().BeTrue();
            v.Url.Should().StartWith("https://upload.wikimedia.org/wikipedia/commons/");
            v.DurationSeconds.Should().BeInRange(5, 60);
            v.Author.Should().NotBeNullOrWhiteSpace();
            v.License.Should().MatchRegex("^(CC0|CC BY|CC BY-SA)( [0-9.]+)?$");
            v.File.Should().NotBeNullOrWhiteSpace();
            SamplePostsFile.Content(post, File.Photos.ToDictionary(p => p.Key))
                .Should().EndWith("Video: " + PlaceIllustrationCatalog.Credit(v.Author!, v.License!));
        }
    }

    [Theory]
    [InlineData(6000, 4000, 1024, 683)]
    [InlineData(500, 333, 500, 333)]
    public void Large_photos_are_shown_as_1024_px_thumbnails(int width, int height, int shownWidth, int shownHeight)
    {
        SamplePostsFile.ImageSize(new("k", "f.jpg", width, height, "a", "CC BY 2.0")).Should().Be((shownWidth, shownHeight));
    }

    [Fact]
    public void Every_sample_account_has_a_known_avatar_and_avatars_are_cc0_or_public_domain()
    {
        File.Users.Should().OnlyContain(u => u.Avatar != null && SeedAvatars.UrlOf(u.Avatar) != null);
        SeedAvatars.All.Should().OnlyContain(a => a.License == "CC0" || a.License == "Public domain");
        SeedAvatars.All.Select(a => a.Key).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Demo_accounts_get_avatars_round_robin_by_number()
    {
        SeedAvatars.ForEmail("demo001@demo.tourv.local").Should().Be(SeedAvatars.Url(SeedAvatars.All[0]));
        SeedAvatars.ForEmail("demo002@demo.tourv.local").Should().Be(SeedAvatars.Url(SeedAvatars.All[1]));
        SeedAvatars.ForEmail($"demo{SeedAvatars.All.Count + 1:000}@demo.tourv.local").Should().Be(SeedAvatars.Url(SeedAvatars.All[0]));
        SeedAvatars.ForEmail("minhanh.di@demo.tourv.local").Should().StartWith("https://commons.wikimedia.org/").And.EndWith("?width=256");
    }

    [Fact]
    public void Every_post_has_five_to_twenty_likes_and_two_to_four_questions_from_other_accounts()
    {
        var users = File.Users.Select(u => u.UserName).ToHashSet();
        File.Posts.Should().OnlyContain(p => p.Likes >= 5 && p.Likes <= SamplePostsFile.MaxLikes);
        File.Posts.Should().OnlyContain(p => p.Comments != null && p.Comments.Count >= 2 && p.Comments.Count <= 4);
        File.Posts.SelectMany(p => p.Comments!.Select(c => (p.Author, c))).Should()
            .OnlyContain(x => users.Contains(x.c.Author) && x.c.Author != x.Author && !string.IsNullOrWhiteSpace(x.c.Reply));
        File.Posts.SelectMany(p => p.Comments!).Should()
            .OnlyContain(c => c.Text.Length <= Comment.ContentMaxLength && c.Reply!.Length <= Comment.ContentMaxLength);
    }

    [Fact]
    public void Seeded_replies_never_state_a_price_as_a_number()
    {
        var price = new System.Text.RegularExpressions.Regex(@"\d[\d.,]*\s*(k|đ|đồng|nghìn|ngàn|vnd)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        File.Posts.SelectMany(p => p.Comments!).Should().OnlyContain(c => !price.IsMatch(c.Text) && !price.IsMatch(c.Reply!));
    }
}
