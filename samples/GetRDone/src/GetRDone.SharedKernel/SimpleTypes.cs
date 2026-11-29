using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;

namespace GetRDone.SharedKernel;

/// <summary>A user of a tenant, keyed by their IdentityServer subject: <c>{TenantId}|{UserGuid}</c>.</summary>
[Alias("SharedKernel.UserId.V1"), GenerateSerializer, Immutable]
public sealed record UserId : TenantKeyValueObject<UserId>
{
    public static Result<UserId> Create(string? value, string? tenantId, string propertyName = nameof(UserId))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .IsTenantGuidKey(tenantId, propertyName)
            .Map(validatedValue => new UserId(validatedValue));
    }
    public static Result<UserId> Create(string? value, string? tenantId, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .IsTenantGuidKey(tenantId, propertyPath, member)
            .Map(validatedValue => new UserId(validatedValue));
    }

    private UserId(string value) : base(value) { }
}

/// <summary>A client of the AMC, such as a bank, that orders appraisals; it belongs to the AMC's tenant.</summary>
[Alias("SharedKernel.ClientId.V1"), GenerateSerializer, Immutable]
public sealed record ClientId : TenantKeyValueObject<ClientId>
{
    public static Result<ClientId> Create(string? value, string? tenantId, string propertyName = nameof(ClientId))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .IsTenantKey(tenantId, propertyName)
            .Map(validatedValue => new ClientId(validatedValue));
    }
    public static Result<ClientId> Create(string? value, string? tenantId, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .IsTenantKey(tenantId, propertyPath, member)
            .Map(validatedValue => new ClientId(validatedValue));
    }

    private ClientId(string value) : base(value) { }
}

/// <summary>A vendor, such as an appraisal firm, that the AMC assigns orders to; it belongs to the AMC's tenant.</summary>
[Alias("SharedKernel.VendorId.V1"), GenerateSerializer, Immutable]
public sealed record VendorId : TenantKeyValueObject<VendorId>
{
    public static Result<VendorId> Create(string? value, string? tenantId, string propertyName = nameof(VendorId))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .IsTenantKey(tenantId, propertyName)
            .Map(validatedValue => new VendorId(validatedValue));
    }
    public static Result<VendorId> Create(string? value, string? tenantId, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .IsTenantKey(tenantId, propertyPath, member)
            .Map(validatedValue => new VendorId(validatedValue));
    }

    private VendorId(string value) : base(value) { }
}

/// <summary>A user's email address, such as the address a notice is sent to.</summary>
[Alias("SharedKernel.EmailAddress.V1"), GenerateSerializer, Immutable]
public sealed record EmailAddress : StringValueObject<EmailAddress>
{
    public static Result<EmailAddress> Create(string? value, string propertyName = nameof(EmailAddress))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .IsEmail(propertyName)
            .Map(validatedValue => new EmailAddress(validatedValue));
    }
    public static Result<EmailAddress> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .IsEmail(propertyPath, member)
            .Map(validatedValue => new EmailAddress(validatedValue));
    }

    private EmailAddress(string value) : base(value) { }
}
