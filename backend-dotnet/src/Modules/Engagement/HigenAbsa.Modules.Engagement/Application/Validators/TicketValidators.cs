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
