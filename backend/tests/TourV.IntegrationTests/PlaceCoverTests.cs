using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TourV.Application.Abstractions;
using TourV.Application.Admin;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.IntegrationTests;

/// <summary>
/// Place covers (chốt 04/12/2026): official photo, else the newest photo of a public post about the place,
/// else a licensed illustration labelled "Ảnh minh họa". Sights never get an illustration.
/// </summary>
[Collection(ApiCollection.Name)]
public class PlaceCoverTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task WithAsync<TService>(Func<TService, Task> action) where TService : notnull
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task<StoredImage> UploadAsync(TestUser user)
    {
        using var bmp = new SKBitmap(64, 48);
        bmp.Erase(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(img.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "bia.jpg");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/media/images?folder=posts") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return await _http.SendAsync(request).ReadAsync<StoredImage>();
    }

    private async Task<PlaceDetailDto> DetailAsync(Guid id) =>
        (await _http.GetFromJsonAsync<PlaceDetailDto>($"/api/v1/places/{id}", TestHelpers.Json))!;

    private async Task<PlaceSummaryDto> SummaryAsync(string q, Guid id) =>
        (await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>($"/api/v1/places?q={Uri.EscapeDataString(q)}", TestHelpers.Json))!
        .Items.Single(p => p.Id == id);

    [Fact]
    public async Task Cover_is_the_official_photo_else_a_public_post_photo_else_a_labelled_illustration()
    {
        var pho = await factory.AddPlaceAsync("Phở Bìa Kiểm Thử", categoryCode: "food");
        var sight = await factory.AddPlaceAsync("Chùa Bìa Kiểm Thử", categoryCode: "sightseeing");
        // Places inserted straight into the database get their cover on the next refresh (start-up, nightly job, OSM import).
        await WithAsync<IPlaceCoverService>(s => s.RefreshAsync([pho, sight], default));

        // 1. No photo yet: the phở illustration, with author and licence for the credit line.
        var detail = await DetailAsync(pho);
        detail.Images.Should().BeEmpty();
        detail.Cover!.Kind.Should().Be(PlaceCoverKind.Illustration);
        detail.Cover.Url.Should().StartWith("https://commons.wikimedia.org/wiki/Special:FilePath/Pho");
        detail.Cover.Attribution.Should().Be("Tayzar44 · CC BY 4.0 · Wikimedia Commons");
        detail.Cover.SourceUrl.Should().StartWith("https://commons.wikimedia.org/wiki/File:");
        var summary = await SummaryAsync("pho bia kiem thu", pho);
        summary.ThumbnailKind.Should().Be(PlaceCoverKind.Illustration);
        summary.ThumbnailUrl.Should().Be(detail.Cover.Url);
        // JSON for the app: the kind is a camelCase string.
        (await (await _http.GetAsync($"/api/v1/places/{pho}")).JsonAsync()).GetProperty("cover").GetProperty("kind").GetString()
            .Should().Be("illustration");

        // A sight gets no illustration (a picture of another pagoda would mislead): the app keeps the category icon.
        (await DetailAsync(sight)).Cover.Should().BeNull();
        (await SummaryAsync("chua bia kiem thu", sight)).ThumbnailKind.Should().Be(PlaceCoverKind.None);

        // 2. A public post with a photo: that photo becomes the cover.
        var author = await factory.SignUpAsync(_http, "cover.author@example.com", "Người Chụp");
        var image = await UploadAsync(author);
        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", author,
            new CreatePostRequest("Tô phở rất ngon", [pho], [new PostImageDto(image.Url, image.Width, image.Height)], Visibility.Public))
            .ReadAsync<PostDto>();
        detail = await DetailAsync(pho);
        detail.Cover.Should().Be(new PlaceCoverDto(image.Url, PlaceCoverKind.Post, null, null));
        (await SummaryAsync("pho bia kiem thu", pho)).ThumbnailKind.Should().Be(PlaceCoverKind.Post);

        // 3. The author makes the post private: its photo is no longer shown on the place.
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}", author, new UpdatePostRequest("Tô phở rất ngon", Visibility.Private)))
            .EnsureSuccessStatusCode();
        (await DetailAsync(pho)).Cover!.Kind.Should().Be(PlaceCoverKind.Illustration);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}", author, new UpdatePostRequest("Tô phở rất ngon", Visibility.Public)))
            .EnsureSuccessStatusCode();
        (await DetailAsync(pho)).Cover!.Kind.Should().Be(PlaceCoverKind.Post);

        // 4. An admin hides the post (QT08), then shows it again.
        await WithAsync<IContentAdminService>(s => s.SetPostHiddenAsync(Guid.Empty, post.Id, true, default));
        (await DetailAsync(pho)).Cover!.Kind.Should().Be(PlaceCoverKind.Illustration);
        await WithAsync<IContentAdminService>(s => s.SetPostHiddenAsync(Guid.Empty, post.Id, false, default));
        (await DetailAsync(pho)).Cover!.Url.Should().Be(image.Url);

        // 5. An official photo wins over everything.
        await WithAsync<IPlaceAdminService>(s => s.AddImageAsync(pho,
            new AddImageRequest("https://upload.wikimedia.org/official-pho.jpg", "Wikimedia Commons", "https://commons.wikimedia.org/wiki/File:X.jpg"), default));
        detail = await DetailAsync(pho);
        detail.Cover.Should().Be(new PlaceCoverDto("https://upload.wikimedia.org/official-pho.jpg", PlaceCoverKind.Official,
            "Wikimedia Commons", "https://commons.wikimedia.org/wiki/File:X.jpg"));
        (await SummaryAsync("pho bia kiem thu", pho)).ThumbnailUrl.Should().Be("https://upload.wikimedia.org/official-pho.jpg");

        // 6. Deleting the post or the official photo falls back step by step.
        await WithAsync<IPlaceAdminService>(s => s.RemoveImageAsync(pho, detail.Images.Single().Id, default));
        (await DetailAsync(pho)).Cover!.Kind.Should().Be(PlaceCoverKind.Post);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{post.Id}", author)).EnsureSuccessStatusCode();
        (await DetailAsync(pho)).Cover!.Kind.Should().Be(PlaceCoverKind.Illustration);
    }

    [Fact]
    public async Task Renaming_a_place_picks_the_illustration_of_its_new_name()
    {
        var id = await factory.AddPlaceAsync("Quán Bún Đổi Tên", categoryCode: "food");
        await WithAsync<IPlaceCoverService>(s => s.RefreshAsync([id], default));
        var before = (await DetailAsync(id)).Cover!.Url;
        before.Should().Contain("B%C3%BAn"); // Bún bò Huế

        await WithAsync<IPlaceAdminService>(async s =>
        {
            var form = (await s.GetAsync(id, default)).Form;
            form.Name = "Lẩu Đổi Tên";
            await s.UpdateAsync(form, default);
        });
        (await DetailAsync(id)).Cover!.Url.Should().Contain("Lau_ABC");
    }
}
