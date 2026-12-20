using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Safety;

namespace TourV.Application.Safety;

public sealed record EmergencyContactDto(Guid Id, string Name, string? Relation, string? PhoneNumber, UserSummaryDto? User);
public sealed record AddEmergencyContactRequest(Guid? ContactUserId, string? PhoneNumber, string Name, string? Relation);

public sealed record HotlineDto(int Id, string Name, string Number, HotlineType Type, int? ProvinceId, string? ProvinceName, DateTime? VerifiedAt, string? SourceUrl = null, DateOnly? SourceCheckedOn = null);
/// <summary>AT03 directory: 112 first, then other national numbers, then the province tourism hotline(s).</summary>
public sealed record HotlineDirectoryDto(int Version, IReadOnlyList<HotlineDto> Items);
public sealed record FacilityDto(Guid Id, string Name, string Category, string? Phone, string? Address, double Latitude, double Longitude, double DistanceKm);
public sealed record ReportHotlineRequest(string? Note);
/// <summary>SOS Offline (chot 05/12/2026): every emergency facility of a province, kept on the phone to find the nearest without network.</summary>
public sealed record FacilityPackDto(int ProvinceId, string Version, IReadOnlyList<FacilityDto> Items);

/// <summary>AT01: up to 5 people to alert (app users get push + realtime; phone-only contacts get the SMS from the phone).</summary>
public interface IEmergencyContactService
{
    Task<IReadOnlyList<EmergencyContactDto>> ListAsync(Guid userId, CancellationToken ct);
    Task<EmergencyContactDto> AddAsync(Guid userId, AddEmergencyContactRequest request, CancellationToken ct);
    Task DeleteAsync(Guid userId, Guid id, CancellationToken ct);
}

public sealed class EmergencyContactService(IAppDbContext db) : IEmergencyContactService
{
    public async Task<IReadOnlyList<EmergencyContactDto>> ListAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.EmergencyContacts.AsNoTracking().Where(c => c.UserId == userId).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var users = await PostQueries.UsersAsync(db, rows.Where(r => r.ContactUserId != null).Select(r => r.ContactUserId!.Value), ct);
        return rows.Select(r => new EmergencyContactDto(r.Id, r.Name, r.Relation, r.PhoneNumber,
            r.ContactUserId is { } u ? users.GetValueOrDefault(u) : null)).ToList();
    }

    public async Task<EmergencyContactDto> AddAsync(Guid userId, AddEmergencyContactRequest request, CancellationToken ct)
    {
        if (await db.EmergencyContacts.CountAsync(c => c.UserId == userId, ct) >= EmergencyContact.MaxPerUser)
            throw AppException.BadRequest("contacts_max", Messages.EmergencyContactsMax(EmergencyContact.MaxPerUser));
        if (request.ContactUserId is { } contactUser)
        {
            if (contactUser == userId || !await db.Users.AnyAsync(u => u.Id == contactUser && !u.IsDeleted, ct))
                throw AppException.NotFound(Messages.UserNotFound);
            if (await db.EmergencyContacts.AnyAsync(c => c.UserId == userId && c.ContactUserId == contactUser, ct))
                throw AppException.Conflict("contact_duplicate", Messages.EmergencyContactDuplicate);
        }
        var phone = NormalizePhone(request.PhoneNumber);
        if (phone is not null && await db.EmergencyContacts.AnyAsync(c => c.UserId == userId && c.PhoneNumber == phone, ct))
            throw AppException.Conflict("contact_duplicate", Messages.EmergencyContactDuplicate);

        var contact = new EmergencyContact
        {
            UserId = userId, ContactUserId = request.ContactUserId, PhoneNumber = phone, Name = request.Name.Trim(),
            Relation = string.IsNullOrWhiteSpace(request.Relation) ? null : request.Relation.Trim(),
        };
        db.EmergencyContacts.Add(contact);
        await db.SaveChangesAsync(ct);
        return (await ListAsync(userId, ct)).First(c => c.Id == contact.Id);
    }

    public async Task DeleteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        if (await db.EmergencyContacts.Where(c => c.Id == id && c.UserId == userId).ExecuteDeleteAsync(ct) == 0)
            throw AppException.NotFound(Messages.EmergencyContactNotFound);
    }

    /// <summary>Keeps digits and a leading "+" ("090 123-4567" -> "0901234567").</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var p = phone.Trim();
        var digits = new string(p.Where(char.IsDigit).ToArray());
        return p.StartsWith('+') ? "+" + digits : digits;
    }

    public static bool IsValidPhone(string? phone) =>
        NormalizePhone(phone) is { } p && p.TrimStart('+').Length is >= 3 and <= 15 && phone!.All(c => char.IsDigit(c) || c is ' ' or '-' or '.' or '+' or '(' or ')');
}

/// <summary>AT03: hotlines from the database with version-based sync, and the 5 nearest emergency facilities.</summary>
public interface IHotlineService
{
    Task<int> CurrentVersionAsync(CancellationToken ct);
    Task<HotlineDirectoryDto> DirectoryAsync(int? provinceId, CancellationToken ct);
    Task<IReadOnlyList<FacilityDto>> NearbyFacilitiesAsync(double lat, double lng, int limit, CancellationToken ct);
    Task<string> FacilityPackVersionAsync(int provinceId, CancellationToken ct);
    Task<FacilityPackDto> FacilityPackAsync(int provinceId, CancellationToken ct);
    Task ReportAsync(Guid userId, int hotlineId, ReportHotlineRequest request, CancellationToken ct);
}

internal static class HotlinePublication
{
    private sealed record Entry(int ProvinceId, string Name, string Number);
    private sealed record DirectorySource(DateOnly CheckedOn, string Source, List<Entry> Entries);
    private static readonly DirectorySource Traffic = ReadTraffic();

    private static DirectorySource ReadTraffic()
    {
        using var stream = typeof(HotlinePublication).Assembly.GetManifestResourceStream("TourV.TrafficHotlines");
        return System.Text.Json.JsonSerializer.Deserialize<DirectorySource>(stream!)!;
    }

    internal static HotlineDto? PublicEntry(Hotline h, string? provinceName)
    {
        string? source;
        DateOnly checkedOn;
        if (h.Type == HotlineType.National && h.ProvinceId is null && h.Number == Hotline.GeneralEmergencyNumber)
        {
            source = "https://congbao.chinhphu.vn/van-ban/quyet-dinh-so-2023-qd-ttg-46258.htm";
            checkedOn = new DateOnly(2026, 12, 20);
        }
        else if (h.Type == HotlineType.Other && h.SourceUrl == Traffic.Source &&
            Traffic.Entries.Any(e => e.ProvinceId == h.ProvinceId && e.Number == h.Number && e.Name == h.Name))
        {
            source = Traffic.Source;
            checkedOn = Traffic.CheckedOn;
        }
        else if (h.VerifiedAt is DateTime verified && Uri.TryCreate(h.SourceUrl, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps)
        {
            source = h.SourceUrl;
            checkedOn = DateOnly.FromDateTime(verified);
        }
        else return null;

        return new(h.Id, h.Name, h.Number, h.Type, h.ProvinceId, provinceName, h.VerifiedAt, source, checkedOn);
    }
}
public sealed class HotlineService(IAppDbContext db) : IHotlineService
{
    public async Task<int> CurrentVersionAsync(CancellationToken ct) =>
        await db.HotlineVersions.Select(v => (int?)v.Version).FirstOrDefaultAsync(ct) ?? 1;

    public async Task<HotlineDirectoryDto> DirectoryAsync(int? provinceId, CancellationToken ct)
    {
        var rows = await db.Hotlines.AsNoTracking()
            .Where(h => h.IsActive && (h.Type == HotlineType.National || (provinceId != null && h.ProvinceId == provinceId)))
            .Select(h => new { h, ProvinceName = db.Provinces.Where(p => p.Id == h.ProvinceId).Select(p => p.Name).FirstOrDefault() })
            .ToListAsync(ct);
        var ordered = rows
            .OrderByDescending(r => r.h.Number == "112")       // 112 always first
            .ThenBy(r => r.h.Type == HotlineType.National ? 0 : r.h.Type == HotlineType.ProvinceTourism ? 1 : 2)
            .ThenBy(r => r.h.DisplayOrder).ThenBy(r => r.h.Name)
            .Select(r => HotlinePublication.PublicEntry(r.h, r.ProvinceName)).OfType<HotlineDto>()
            .ToList();
        return new HotlineDirectoryDto(await CurrentVersionAsync(ct), ordered);
    }

    private IQueryable<Place> ProvinceFacilities(int provinceId) => db.Places.AsNoTracking()
        .Where(p => p.ProvinceId == provinceId && p.Category.IsEmergency && p.Status == PlaceStatus.Approved);

    /// <summary>Changes when a facility of the province is added, edited or removed (count + last update).</summary>
    public async Task<string> FacilityPackVersionAsync(int provinceId, CancellationToken ct)
    {
        var stats = await ProvinceFacilities(provinceId).GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Last = g.Max(p => p.UpdatedAt) }).FirstOrDefaultAsync(ct);
        return stats is null ? "0" : $"{stats.Count}-{stats.Last.Ticks}";
    }

    public async Task<FacilityPackDto> FacilityPackAsync(int provinceId, CancellationToken ct)
    {
        var version = await FacilityPackVersionAsync(provinceId, ct);
        var items = await ProvinceFacilities(provinceId).OrderBy(p => p.Name)
            .Select(p => new FacilityDto(p.Id, p.Name, p.Category.Name, p.Phone, p.Address, p.Location.Y, p.Location.X, 0))
            .ToListAsync(ct);
        return new FacilityPackDto(provinceId, version, items);
    }

    public async Task<IReadOnlyList<FacilityDto>> NearbyFacilitiesAsync(double lat, double lng, int limit, CancellationToken ct)
    {
        var point = Geo.Point(lat, lng);
        var rows = await db.Places.AsNoTracking()
            .Where(p => p.Category.IsEmergency && p.Status == PlaceStatus.Approved && p.Location.IsWithinDistance(point, 50_000))
            .OrderBy(p => p.Location.Distance(point))
            .Take(Math.Clamp(limit, 1, 20))
            .Select(p => new { p.Id, p.Name, Category = p.Category.Name, p.Phone, p.Address, Lat = p.Location.Y, Lng = p.Location.X })
            .ToListAsync(ct);
        return rows.Select(r => new FacilityDto(r.Id, r.Name, r.Category, r.Phone, r.Address, r.Lat, r.Lng,
            Math.Round(Geo.HaversineMeters(lat, lng, r.Lat, r.Lng) / 1000, 2))).ToList();
    }

    public async Task ReportAsync(Guid userId, int hotlineId, ReportHotlineRequest request, CancellationToken ct)
    {
        if (!await db.Hotlines.AnyAsync(h => h.Id == hotlineId, ct)) throw AppException.NotFound(Messages.HotlineNotFound);
        db.HotlineReports.Add(new HotlineReport { HotlineId = hotlineId, UserId = userId, Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim() });
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>TK06: emergency contacts and SOS history (locations) are personal data.</summary>
public sealed class SafetyDataEraser(IAppDbContext db) : IAccountDataEraser
{
    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.EmergencyContacts.Where(c => c.UserId == userId || c.ContactUserId == userId).ExecuteDeleteAsync(ct);
        await db.SosAcknowledgements.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
        await db.SosEvents.Where(e => e.UserId == userId).ExecuteDeleteAsync(ct);
    }
}

internal sealed class AddEmergencyContactRequestValidator : AbstractValidator<AddEmergencyContactRequest>
{
    public AddEmergencyContactRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.EmergencyContactNameRequired).MaximumLength(100);
        RuleFor(x => x.Relation).MaximumLength(50);
        RuleFor(x => x).Must(x => x.ContactUserId != null || !string.IsNullOrWhiteSpace(x.PhoneNumber))
            .WithName("phoneNumber").WithMessage(Messages.EmergencyContactTarget);
        RuleFor(x => x.PhoneNumber).Must(EmergencyContactService.IsValidPhone).When(x => !string.IsNullOrWhiteSpace(x.PhoneNumber))
            .WithMessage(Messages.PhoneInvalid);
    }
}

internal sealed class ReportHotlineRequestValidator : AbstractValidator<ReportHotlineRequest>
{
    public ReportHotlineRequestValidator() => RuleFor(x => x.Note).MaximumLength(500);
}
