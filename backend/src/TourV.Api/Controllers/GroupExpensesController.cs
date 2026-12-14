using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Itineraries;

namespace TourV.Api.Controllers;

/// <summary>NH03 group expenses (decided 2026-12-06): who paid what, who owes whom. Members only; no money is moved.</summary>
[ApiController]
[Route("api/v1/groups/{groupId:guid}/expenses")]
public sealed class GroupExpensesController(IGroupExpenseService expenses) : ControllerBase
{
    [HttpGet]
    public Task<GroupExpensesDto> List(Guid groupId, CancellationToken ct) => expenses.ListAsync(User.GetUserId(), groupId, ct);

    [HttpPost]
    public async Task<ActionResult<GroupExpensesDto>> Add(Guid groupId, SaveGroupExpenseRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await expenses.AddAsync(User.GetUserId(), groupId, request, ct));

    [HttpPut("{expenseId:guid}")]
    public Task<GroupExpensesDto> Update(Guid groupId, Guid expenseId, SaveGroupExpenseRequest request, CancellationToken ct) =>
        expenses.UpdateAsync(User.GetUserId(), groupId, expenseId, request, ct);

    [HttpDelete("{expenseId:guid}")]
    public Task<GroupExpensesDto> Delete(Guid groupId, Guid expenseId, CancellationToken ct) =>
        expenses.DeleteAsync(User.GetUserId(), groupId, expenseId, ct);

    /// <summary>Records a repayment From → To (the "Đã trả" button of a suggested transfer).</summary>
    [HttpPost("settle")]
    public Task<GroupExpensesDto> Settle(Guid groupId, SettleExpenseRequest request, CancellationToken ct) =>
        expenses.SettleAsync(User.GetUserId(), groupId, request, ct);
}
