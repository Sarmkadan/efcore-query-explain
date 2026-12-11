using Microsoft.Extensions.Options;

namespace EfCore.QueryExplain;

/// <summary>
/// Reports every invalid <see cref="QueryExplainOptions"/> value from <see cref="QueryExplainOptionsValidator.GetErrors"/>
/// as a separate failure, so <see cref="OptionsValidationException.Failures"/> names each problem.
/// </summary>
internal sealed class QueryExplainOptionsValidateOptions : IValidateOptions<QueryExplainOptions>
{
    /// <summary>
    /// Validates <paramref name="options"/> for every options name.
    /// </summary>
    /// <param name="name">The options name being validated. Ignored; the same rules apply to every name.</param>
    /// <param name="options">The bound options to check.</param>
    /// <returns><see cref="ValidateOptionsResult.Success"/> when valid; otherwise a failure listing each error.</returns>
    public ValidateOptionsResult Validate(string? name, QueryExplainOptions options)
    {
        var errors = QueryExplainOptionsValidator.GetErrors(options);

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
