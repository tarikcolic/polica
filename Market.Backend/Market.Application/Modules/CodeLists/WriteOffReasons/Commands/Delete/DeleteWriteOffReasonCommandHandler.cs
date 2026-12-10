namespace Market.Application.Modules.CodeLists.WriteOffReasons.Commands.Delete;

/// <summary>
/// Polica (#6): deletes a write-off reason (soft delete, same as DeleteManufacturerCommandHandler).
/// </summary>
public sealed class DeleteWriteOffReasonCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<DeleteWriteOffReasonCommand, Unit>
{
    public async Task<Unit> Handle(DeleteWriteOffReasonCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može brisati razloge otpisa.");

        var reason = await ctx.WriteOffReasons
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new MarketNotFoundException($"Razlog otpisa (ID={request.Id}) nije pronađen.");

        // In-use check (deferred from #6, added in #20 together with WriteOff.WriteOffReasonId): a reason that any
        // write-off uses (pending, approved or rejected) must not be deleted, or the write-off list and the loss report
        // would show write-offs without a reason. It has to be checked in code: a soft delete is an UPDATE
        // (IsDeleted = 1), so the foreign key (Restrict) in the database would never stop it. 409, the same as the
        // manufacturer check (#10); the code list screen shows the message in a snackbar.
        var writeOffCount = await ctx.WriteOffs.CountAsync(x => x.WriteOffReasonId == reason.Id, ct);
        if (writeOffCount > 0)
        {
            throw new MarketBusinessRuleException("codelist.in_use",
                $"Razlog otpisa \"{reason.Name}\" se koristi kod {writeOffCount} otpis(a) i ne može se obrisati.");
        }

        // Marked Deleted → saved as IsDeleted = 1 by DatabaseContext.ApplyAuditAndSoftDelete.
        ctx.WriteOffReasons.Remove(reason);
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
