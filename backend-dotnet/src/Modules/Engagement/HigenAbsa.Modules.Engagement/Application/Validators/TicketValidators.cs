using FluentValidation;
using HigenAbsa.Modules.Engagement.Application.DTOs;

namespace HigenAbsa.Modules.Engagement.Application.Validators;

public sealed class UpdateTicketStatusRequestValidator : AbstractValidator<UpdateTicketStatusRequest>
{
    private static readonly string[] ValidStatuses = ["OPEN", "IN_PROGRESS", "RESOLVED", "CLOSED"];

    public UpdateTicketStatusRequestValidator()
    {
        RuleFor(x => x.Status)
            .NotEmpty()
            .Must(s => ValidStatuses.Contains(s))
            .WithMessage("Status must be OPEN, IN_PROGRESS, RESOLVED, or CLOSED.");
    }
}

public sealed class ResolveTicketRequestValidator : AbstractValidator<ResolveTicketRequest>
{
    public ResolveTicketRequestValidator()
    {
        RuleFor(x => x.ResolutionNotes)
            .NotEmpty().WithMessage("Resolution notes are required.")
            .MaximumLength(4000);
    }
}

public sealed class CreateTicketRequestValidator : AbstractValidator<CreateTicketRequest>
{
    private static readonly string[] ValidPriorities = ["LOW", "MEDIUM", "HIGH", "URGENT"];

    public CreateTicketRequestValidator()
    {
        RuleFor(x => x.ReviewId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        When(x => !string.IsNullOrWhiteSpace(x.Priority), () =>
        {
            RuleFor(x => x.Priority!)
                .Must(p => ValidPriorities.Contains(p.Trim().ToUpperInvariant()))
                .WithMessage("Priority must be LOW, MEDIUM, HIGH, or URGENT.");
        });
    }
}
