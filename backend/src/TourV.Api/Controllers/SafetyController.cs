using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Common;
using TourV.Application.Safety;
using TourV.Domain.Common;

namespace TourV.Api.Controllers;

/// <summary>AT01 emergency contacts, AT03 emergency directory.</summary>
[ApiController]
[Route("api/v1")]
public sealed class SafetyController(IEmergencyContactService contacts, IHotlineService hotlines) : ControllerBase
{
    [HttpGet("me/emergency-contacts")]
    public Task<IReadOnlyList<EmergencyContactDto>> Contacts(CancellationToken ct) => contacts.ListAsync(User.GetUserId(), ct);

    [HttpPost("me/emergency-contacts")]
    public async Task<ActionResult<EmergencyContactDto>> AddContact(AddEmergencyContactRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await contacts.AddAsync(User.GetUserId(), request, ct));

    [HttpDelete("me/emergency-contacts/{id:guid}")]
    public async Task<IActionResult> DeleteContact(Guid id, CancellationToken ct)
    {
        await contacts.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    /// <summary>AT03: 304 when the app already has this version (offline copy is up to date).</summary>
    [HttpGet("hotlines")]
    [AllowAnonymous]
    public async Task<IActionResult> Hotlines([FromQuery] int? provinceId, [FromQuery] int? version, CancellationToken ct)
    {
        var current = await hotlines.CurrentVersionAsync(ct);
        Response.Headers.ETag = $"\"{current}\"";
        if (version == current) return StatusCode(StatusCodes.Status304NotModified);
        return Ok(await hotlines.DirectoryAsync(provinceId, ct));
    }

    /// <summary>AT03: the 5 nearest emergency facilities (hospital, clinic, police, fuel station).</summary>
    [HttpGet("hotlines/facilities")]
    [AllowAnonymous]
    public Task<IReadOnlyList<FacilityDto>> Facilities([FromQuery] double lat, [FromQuery] double lng, [FromQuery] int limit = 5, CancellationToken ct = default)
    {
        if (!Geo.IsValidCoordinate(lat, lng))
            throw AppException.Validation(new Dictionary<string, string[]> { ["lat"] = [Messages.CoordinatesInvalid] });
        return hotlines.NearbyFacilitiesAsync(lat, lng, limit, ct);
    }

    /// <summary>
    /// SOS Offline (chốt 05/12/2026): all emergency facilities of a province, downloaded ahead so the app can find the
    /// nearest ones without network. 304 when the app already has this version.
    /// </summary>
    [HttpGet("hotlines/facilities/pack")]
    [AllowAnonymous]
    public async Task<IActionResult> FacilityPack([FromQuery] int provinceId, [FromQuery] string? version, CancellationToken ct)
    {
        var current = await hotlines.FacilityPackVersionAsync(provinceId, ct);
        if (version == current) return StatusCode(StatusCodes.Status304NotModified);
        return Ok(await hotlines.FacilityPackAsync(provinceId, ct));
    }

    /// <summary>SOS Online/Offline: the app checks whether the server can be reached (no data, no login).</summary>
    [HttpGet("ping")]
    [AllowAnonymous]
    public IActionResult Ping() => NoContent();

    /// <summary>QT05: report a wrong number.</summary>
    [HttpPost("hotlines/{id:int}/reports")]
    public async Task<IActionResult> ReportHotline(int id, ReportHotlineRequest request, CancellationToken ct)
    {
        await hotlines.ReportAsync(User.GetUserId(), id, request, ct);
        return NoContent();
    }
}

/// <summary>AT02 SOS.</summary>
[ApiController]
[Route("api/v1/sos")]
public sealed class SosController(ISosService sos) : ControllerBase
{
    /// <summary>Start an SOS (returns the open one when there is already one: alreadyActive = true).</summary>
    [HttpPost]
    public Task<SosEventDto> Start(StartSosRequest request, CancellationToken ct) => sos.StartAsync(User.GetUserId(), request, ct);

    [HttpGet("active")]
    public async Task<IActionResult> Active(CancellationToken ct) =>
        await sos.ActiveAsync(User.GetUserId(), ct) is { } e ? Ok(e) : NoContent();

    [HttpGet("incoming")]
    public Task<IReadOnlyList<SosEventDto>> Incoming(CancellationToken ct) => sos.IncomingAsync(User.GetUserId(), ct);

    [HttpGet("{id:guid}")]
    public Task<SosEventDto> Get(Guid id, CancellationToken ct) => sos.GetAsync(User.GetUserId(), id, ct);

    [HttpGet("{id:guid}/locations")]
    public Task<IReadOnlyList<SosLocationDto>> Locations(Guid id, CancellationToken ct) => sos.LocationsAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/locations")]
    public Task<SosEventDto> AddLocation(Guid id, SosLocationRequest request, CancellationToken ct) => sos.AddLocationAsync(User.GetUserId(), id, request, ct);

    /// <summary>SOS Offline: positions saved on the phone while it had no network, sent together with their own time.</summary>
    [HttpPost("{id:guid}/locations/sync")]
    public Task<SosEventDto> SyncLocations(Guid id, SyncSosLocationsRequest request, CancellationToken ct) =>
        sos.SyncLocationsAsync(User.GetUserId(), id, request, ct);

    [HttpPost("{id:guid}/ack")]
    public Task<SosEventDto> Acknowledge(Guid id, CancellationToken ct) => sos.AcknowledgeAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/resolve")]
    public Task<SosEventDto> Resolve(Guid id, CancellationToken ct) => sos.ResolveAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/cancel")]
    public Task<SosEventDto> Cancel(Guid id, CancellationToken ct) => sos.CancelAsync(User.GetUserId(), id, ct);
}

/// <summary>AT04 (P2): safety timer with check-in; contacts and group members are alerted when the user does not check in.</summary>
[ApiController]
[Route("api/v1/safety-timers")]
public sealed class SafetyTimersController(ISafetyTimerService timers) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<SafetyTimerDto>> Start(StartSafetyTimerRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await timers.StartAsync(User.GetUserId(), request, ct));

    /// <summary>The running timer, or 204 when there is none.</summary>
    [HttpGet("active")]
    public async Task<ActionResult<SafetyTimerDto>> Active(CancellationToken ct) =>
        await timers.ActiveAsync(User.GetUserId(), ct) is { } t ? t : NoContent();

    [HttpPost("{id:guid}/extend")]
    public Task<SafetyTimerDto> Extend(Guid id, ExtendSafetyTimerRequest request, CancellationToken ct) => timers.ExtendAsync(User.GetUserId(), id, request, ct);

    [HttpPost("{id:guid}/checkin")]
    public Task<SafetyTimerDto> CheckIn(Guid id, CancellationToken ct) => timers.CheckInAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/cancel")]
    public Task<SafetyTimerDto> Cancel(Guid id, CancellationToken ct) => timers.CancelAsync(User.GetUserId(), id, ct);
}
