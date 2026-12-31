using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;

using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Abstractions;

/// <summary>The name of a tenant, client or vendor, such as "Riverbend Bank &amp; Trust".</summary>
[Alias("Organizations.OrganizationName.V1"), GenerateSerializer, Immutable]
public sealed record OrganizationName : StringValueObject<OrganizationName>
{
    public const int MaxLength = 200;

    public static Result<OrganizationName> Create(string? value, string propertyName = nameof(OrganizationName))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .MaxLength(MaxLength, propertyName)
            .Map(validatedValue => new OrganizationName(validatedValue));
    }
    public static Result<OrganizationName> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .MaxLength(MaxLength, propertyPath, member)
            .Map(validatedValue => new OrganizationName(validatedValue));
    }

    private OrganizationName(string value) : base(value) { }
}

/// <summary>The name a user is shown by, such as "Claire Hollis".</summary>
[Alias("Organizations.DisplayName.V1"), GenerateSerializer, Immutable]
public sealed record DisplayName : StringValueObject<DisplayName>
{
    public const int MaxLength = 100;

    public static Result<DisplayName> Create(string? value, string propertyName = nameof(DisplayName))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .MaxLength(MaxLength, propertyName)
            .Map(validatedValue => new DisplayName(validatedValue));
    }
    public static Result<DisplayName> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .MaxLength(MaxLength, propertyPath, member)
            .Map(validatedValue => new DisplayName(validatedValue));
    }

    private DisplayName(string value) : base(value) { }
}

/// <summary>A user's job title, such as "Client Services Manager".</summary>
[Alias("Organizations.JobTitle.V1"), GenerateSerializer, Immutable]
public sealed record JobTitle : StringValueObject<JobTitle>
{
    public const int MaxLength = 100;

    public static Result<JobTitle> Create(string? value, string propertyName = nameof(JobTitle))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .MaxLength(MaxLength, propertyName)
            .Map(validatedValue => new JobTitle(validatedValue));
    }
    public static Result<JobTitle> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .MaxLength(MaxLength, propertyPath, member)
            .Map(validatedValue => new JobTitle(validatedValue));
    }

    private JobTitle(string value) : base(value) { }
}

/// <summary>One of the <see cref="UserRoles"/> a user is given.</summary>
[Alias("Organizations.Role.V1"), GenerateSerializer, Immutable]
public sealed record Role : StringValueObject<Role>
{
    public static Result<Role> Create(string? value, string propertyName = nameof(Role))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .Ensure(IsKnown, () => UnknownRole(propertyName))
            .Map(validatedValue => new Role(validatedValue));
    }
    public static Result<Role> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .Ensure(IsKnown, () => UnknownRole(propertyPath.Format(member)))
            .Map(validatedValue => new Role(validatedValue));
    }

    /// <summary>
    ///     Validates the roles of a user, who must have at least one, naming each one that fails by its index (such as
    ///     <c>Roles[1]</c>), and returns them without duplicates.
    /// </summary>
    public static Result<string[]> CreateAll(string[]? values, string propertyName)
        => ValidateAll(values, propertyName, (value, target) => Create(value, target).Map(role => (string)role));

    private Role(string value) : base(value) { }

    private static bool IsKnown(string value) => UserRoles.All.Contains(value, StringComparer.Ordinal);

    private static Error UnknownRole(string target)
        => new ValidationError(target, ValidationErrorCodes.InvalidFormat, ValidatorErrorStrings.InvalidFormat, target);

    internal static Result<string[]> ValidateAll(string[]? values, string propertyName, Func<string?, string, Result<string>> create)
    {
        if (values is null || values.Length == 0)
        {
            return Result.Failure<string[]>(
                new ValidationError(propertyName, ValidationErrorCodes.NotEmpty, ValidatorErrorStrings.NotEmpty, propertyName));
        }

        var results = values.Select((value, i) => create(value, $"{propertyName}[{i}]")).ToArray();
        return Result.CombineForValidation(results.Select(result => (Result)result))
            .Map(() => results.Select(result => result.Value).Distinct(StringComparer.Ordinal).ToArray());
    }
}

/// <summary>A US state a vendor is licensed to appraise in, as its two-letter postal abbreviation, such as "VA".</summary>
[Alias("Organizations.LicensedState.V1"), GenerateSerializer, Immutable]
public sealed record LicensedState : StringValueObject<LicensedState>
{
    public static Result<LicensedState> Create(string? value, string propertyName = nameof(LicensedState))
    {
        return Result.NotNullOrWhitespace(value, propertyName)
            .IsUSPostalStateAbbreviation(propertyName)
            .Map(validatedValue => new LicensedState(validatedValue.ToUpperInvariant()));
    }
    public static Result<LicensedState> Create(string? value, PropertyPath propertyPath, string member)
    {
        return Result.NotNullOrWhitespace(value, propertyPath, member)
            .IsUSPostalStateAbbreviation(propertyPath, member)
            .Map(validatedValue => new LicensedState(validatedValue.ToUpperInvariant()));
    }

    /// <summary>
    ///     Validates the states a vendor is licensed in, which must include at least one, naming each one that fails by its
    ///     index (such as <c>LicensedStates[1]</c>), and returns them upper-cased without duplicates.
    /// </summary>
    public static Result<string[]> CreateAll(string[]? values, string propertyName)
        => Role.ValidateAll(values, propertyName, (value, target) => Create(value, target).Map(state => (string)state));

    private LicensedState(string value) : base(value) { }
}
