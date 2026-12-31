using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions;
using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Orders.Grains.OrderAggregate;

public sealed partial class OrderGrain
{
    public async Task<Result<SendDescriptionOfWorkSubmittedNoticeResponse>> SendDescriptionOfWorkSubmittedNoticeAsync(
        SendDescriptionOfWorkSubmittedNoticeCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
            var recipients = command.Recipients ?? [];
            var recipientsPath = PropertyPath.Root.Append(nameof(command.Recipients));

            return await Result.CombineForValidation(
                    OrderId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var orderId),
                    UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(DescriptionOfWorkSubmittedNoticeSent.InitiatedBy))
                        .Deconstruct(out var initiatedBy),
                    DescriptionOfWorkId.Create(command.DescriptionOfWorkId, tenantId, nameof(command.DescriptionOfWorkId))
                        .Deconstruct(out var descriptionOfWorkId),
                    DescriptionOfWorkVersion.Create(command.DescriptionOfWorkVersion, nameof(command.DescriptionOfWorkVersion))
                        .Deconstruct(out var version),
                    Result.NotEmpty(recipients, nameof(command.Recipients)),
                    Result.CombineForValidation(recipients.SelectMany((recipient, i) => new Result[]
                    {
                        UserId.Create(recipient?.UserId, tenantId, recipientsPath.Index(i), nameof(ClientNoticeRecipient.UserId)),
                        EmailAddress.Create(recipient?.Email, recipientsPath.Index(i), nameof(ClientNoticeRecipient.Email))
                    })),
                    EmailSubject.Create(command.Subject, nameof(command.Subject)).Deconstruct(out var subject))
                .Ensure(() => State.Status != OrderStatus.None,
                    () => RequestErrors.NewNotFound("The order was not found."))
                .Bind(() => _permissions.CanSendDescriptionOfWorkSubmittedNotice(initiatedBy!))
                .Ensure(() => State.DescriptionOfWork is { } current
                        && current.Id == (string)descriptionOfWorkId! && (int)version! <= current.Version,
                    () => RequestErrors.NewNotFound("The description of work version was not found."))
                .Bind(() => _permissions.AreCreditApproversAsync(State, recipients.Select(recipient => recipient.UserId).ToArray()))
                .BindWithStreamTransaction(this, transaction =>
                {
                    // Each version's notice is sent once; another attempt is an earlier attempt of the automation. The notice of
                    // a version that was revised before it was recorded is still recorded, since the email went out.
                    if (State.DescriptionOfWork!.NoticeSentVersion >= (int)version!)
                    {
                        return;
                    }
                    transaction.Apply(new DescriptionOfWorkSubmittedNoticeSent
                    {
                        OrderId = orderId!,
                        DescriptionOfWorkId = descriptionOfWorkId!,
                        DescriptionOfWorkVersion = (int)version!,
                        Recipients = recipients,
                        Subject = subject!,
                        InitiatedBy = initiatedBy!,
                        OccurredAt = DateTimeOffset.UtcNow
                    });
                })
                .Map(response => new SendDescriptionOfWorkSubmittedNoticeResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }

    public async Task<Result<bool>> IsDescriptionOfWorkSubmittedNoticeDueAsync(string descriptionOfWorkId, int descriptionOfWorkVersion)
    {
        return await Result.Success().BindTry(() =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

            return Task.FromResult(Result.CombineForValidation(
                    UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId).Deconstruct(out var userId),
                    DescriptionOfWorkId.Create(descriptionOfWorkId, tenantId, nameof(descriptionOfWorkId)).Deconstruct(out var validId),
                    DescriptionOfWorkVersion.Create(descriptionOfWorkVersion, nameof(descriptionOfWorkVersion)).Deconstruct(out var version))
                .Ensure(() => State.Status != OrderStatus.None,
                    () => RequestErrors.NewNotFound("The order was not found."))
                .Bind(() => _permissions.CanSendDescriptionOfWorkSubmittedNotice(userId!))
                .Ensure(() => State.DescriptionOfWork?.Id == (string)validId!,
                    () => RequestErrors.NewNotFound("The description of work was not found."))
                .Map(() => State.DescriptionOfWork is { Approved: false } current
                    && current.Version == (int)version!
                    && !(current.NoticeSentVersion >= current.Version)));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class OrderState
{
    private void Handle(DescriptionOfWorkSubmittedNoticeSent evt)
        => DescriptionOfWork = DescriptionOfWork! with { NoticeSentVersion = evt.DescriptionOfWorkVersion };
}
