using FluentValidation;
using Portfolio.API.Core.Entities;
using Portfolio.API.Features.Admin;

namespace Portfolio.API.Features.Telemetry;

/// <summary>A page view must name a page on this site; anything else is not from the website.</summary>
public class VisitorPingValidator : AbstractValidator<VisitorPingDto>
{
    public VisitorPingValidator()
    {
        RuleFor(x => x.Path)
            .NotEmpty().WithMessage("Send the page's path.")
            .MaximumLength(255).WithMessage("The path must not exceed 255 characters.")
            .Must(p => p.StartsWith('/') && !p.StartsWith("//")).WithMessage("The path must start with a single /.");
        RuleFor(x => x.Referrer).MaximumLength(2048).WithMessage("The referrer must not exceed 2048 characters.");
    }
}

/// <summary>Rules for the admin visits query: search, people/bots, date range and paging.</summary>
public class VisitQueryValidator : AbstractValidator<VisitQuery>
{
    public static readonly string[] Labels = { VisitLabels.Human, VisitLabels.Bot };

    public VisitQueryValidator()
    {
        RuleFor(x => x.Search).MaximumLength(100).WithMessage("Search must not exceed 100 characters.");
        RuleFor(x => x.Label)
            .Must(l => string.IsNullOrWhiteSpace(l) || Labels.Contains(l))
            .WithMessage("Label must be likely-human or bot.");
        RuleFor(x => x.Page)
            .InclusiveBetween(1, ActivityLogQueryValidator.MaxPage)
            .WithMessage($"Page must be between 1 and {ActivityLogQueryValidator.MaxPage}.");
        RuleFor(x => x.PageSize)
            .Must(size => ActivityLogQueryValidator.AllowedPageSizes.Contains(size))
            .WithMessage("Page size must be 10, 20, 30 or 50.");
        RuleFor(x => x)
            .Must(x => x.From == null || x.To == null || x.From <= x.To)
            .OverridePropertyName("From")
            .WithMessage("The start date must not be after the end date.");
    }
}
