namespace Market.Application.Modules.Settings.Commands.Update;

/// <summary>
/// Polica (#11): saves the four settings into the single AppSettings row.
/// </summary>
public sealed class UpdateAppSettingsCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<UpdateAppSettingsCommand, Unit>
{
    public async Task<Unit> Handle(UpdateAppSettingsCommand request, CancellationToken ct)
    {
        // Defense in depth: the endpoint has the "Admin" policy, the handler checks the role again.
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Samo administrator može mijenjati postavke.");

        // TRACKING query: EF writes an UPDATE with only the changed columns.
        var settings = await ctx.AppSettings
            .FirstOrDefaultAsync(x => x.Id == AppSettingsEntity.SingletonId, ct);

        // The migration seeds the row; if someone deleted it by hand, saving simply creates it again (Id = 1).
        if (settings is null)
        {
            settings = new AppSettingsEntity { Id = AppSettingsEntity.SingletonId };
            ctx.AppSettings.Add(settings);
        }

        settings.ExpiryAlertFirstThresholdDays = request.ExpiryAlertFirstThresholdDays;
        settings.ExpiryAlertSecondThresholdDays = request.ExpiryAlertSecondThresholdDays;
        settings.MinShelfLifeOnReceiptDays = request.MinShelfLifeOnReceiptDays;
        settings.TransferSuggestionLookbackDays = request.TransferSuggestionLookbackDays;

        // The next call of IAppSettingsService.GetAsync (any request, the #16 job) already sees the new values:
        // there is no cache to refresh.
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
