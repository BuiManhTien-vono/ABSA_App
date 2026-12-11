using FluentValidation;
using HigenAbsa.Modules.Engagement.Application.DTOs;

namespace HigenAbsa.Modules.Engagement.Application.Validators;

public sealed class CreateTemplateRequestValidator : AbstractValidator<CreateTemplateRequest>
{
    public CreateTemplateRequestValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Template title is required.")
            .MaximumLength(200);

        RuleFor(x => x.ContentTemplate)
            .NotEmpty().WithMessage("ContentTemplate is required.")
            .MaximumLength(2000);

        When(x => x.TargetRating.HasValue, () =>
        {
            RuleFor(x => x.TargetRating!.Value).InclusiveBetween((byte)1, (byte)5);
        });
    }
}

public sealed class UpdateTemplateRequestValidator : AbstractValidator<UpdateTemplateRequest>
{
    public UpdateTemplateRequestValidator()
    {
        When(x => x.Title != null, () =>
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        });

        When(x => x.TargetRating.HasValue, () =>
        {
            RuleFor(x => x.TargetRating!.Value).InclusiveBetween((byte)1, (byte)5);
        });
    }
}

public sealed class CreateRuleRequestValidator : AbstractValidator<CreateRuleRequest>
{
    private static readonly HashSet<string> ValidActionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "AUTO_REPLY_IMMEDIATELY",
        "AUTO_REPLY_DELAYED",
        "DRAFT_FOR_REVIEW",
        "CREATE_TICKET_ONLY"
    };

    public CreateRuleRequestValidator()
    {
        RuleFor(x => x.RuleName)
            .NotEmpty().WithMessage("RuleName is required.")
            .MaximumLength(200);

        RuleFor(x => x.MinRating).InclusiveBetween((byte)1, (byte)5);
        RuleFor(x => x.MaxRating).InclusiveBetween((byte)1, (byte)5);
        RuleFor(x => x).Must(x => x.MinRating <= x.MaxRating)
            .WithMessage("MinRating cannot be greater than MaxRating.");

        RuleFor(x => x.ActionType)
            .NotEmpty()
            .Must(a => ValidActionTypes.Contains(a.Trim()))
            .WithMessage("ActionType must be AUTO_REPLY_IMMEDIATELY, AUTO_REPLY_DELAYED, DRAFT_FOR_REVIEW, or CREATE_TICKET_ONLY.");

        RuleFor(x => x.DelayMinutes).GreaterThanOrEqualTo(0);
        When(x => string.Equals(x.ActionType?.Trim(), "AUTO_REPLY_DELAYED", StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(x => x.DelayMinutes)
                .GreaterThanOrEqualTo(1)
                .WithMessage("DelayMinutes must be at least 1 when ActionType is AUTO_REPLY_DELAYED.");
        });
    }
}

public sealed class UpdateRuleRequestValidator : AbstractValidator<UpdateRuleRequest>
{
    private static readonly HashSet<string> ValidActionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "AUTO_REPLY_IMMEDIATELY",
        "AUTO_REPLY_DELAYED",
        "DRAFT_FOR_REVIEW",
        "CREATE_TICKET_ONLY"
    };

    public UpdateRuleRequestValidator()
    {
        When(x => x.RuleName != null, () =>
        {
            RuleFor(x => x.RuleName).NotEmpty().MaximumLength(200);
        });

        When(x => x.MinRating.HasValue, () =>
        {
            RuleFor(x => x.MinRating!.Value).InclusiveBetween((byte)1, (byte)5);
        });

        When(x => x.MaxRating.HasValue, () =>
        {
            RuleFor(x => x.MaxRating!.Value).InclusiveBetween((byte)1, (byte)5);
        });

        When(x => x.MinRating.HasValue && x.MaxRating.HasValue, () =>
        {
            RuleFor(x => x).Must(x => x.MinRating!.Value <= x.MaxRating!.Value)
                .WithMessage("MinRating cannot be greater than MaxRating.");
        });

        When(x => !string.IsNullOrWhiteSpace(x.ActionType), () =>
        {
            RuleFor(x => x.ActionType!)
                .Must(a => ValidActionTypes.Contains(a.Trim()))
                .WithMessage("ActionType must be AUTO_REPLY_IMMEDIATELY, AUTO_REPLY_DELAYED, DRAFT_FOR_REVIEW, or CREATE_TICKET_ONLY.");
        });

        When(x => x.DelayMinutes.HasValue, () =>
        {
            RuleFor(x => x.DelayMinutes!.Value).GreaterThanOrEqualTo(0);
        });
    }
}

public sealed class SendResponseRequestValidator : AbstractValidator<SendResponseRequest>
{
    public SendResponseRequestValidator()
    {
        RuleFor(x => x.ResponseText)
            .NotEmpty().WithMessage("ResponseText is required.")
            .MaximumLength(500).WithMessage("ResponseText cannot exceed 500 characters.");
    }
}

