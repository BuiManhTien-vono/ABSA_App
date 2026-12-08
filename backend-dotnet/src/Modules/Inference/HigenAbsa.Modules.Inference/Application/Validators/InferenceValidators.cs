using FluentValidation;
using HigenAbsa.Modules.Inference.Application.DTOs;

namespace HigenAbsa.Modules.Inference.Application.Validators;

public sealed class PredictRequestValidator : AbstractValidator<PredictRequest>
{
    public PredictRequestValidator()
    {
        RuleFor(x => x.Text)
            .NotEmpty().WithMessage("Text cannot be empty or whitespace only.")
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Text cannot be empty or whitespace only.")
            .MaximumLength(5000).WithMessage("Text exceeds maximum length of 5000 characters.");
    }
}

public sealed class BatchPredictRequestValidator : AbstractValidator<BatchPredictRequest>
{
    public BatchPredictRequestValidator()
    {
        RuleFor(x => x.Texts)
            .NotNull()
            .NotEmpty().WithMessage("Texts list cannot be empty.")
            .Must(list => list.Count <= 100).WithMessage("Batch size exceeds maximum limit of 100 items.");
    }
}

public sealed class SubmitLabelFeedbackRequestValidator : AbstractValidator<SubmitLabelFeedbackRequest>
{
    private static readonly string[] ValidOveralls = ["POS", "NEG", "NEU", "MIXED"];
    private static readonly string[] ValidSentiments = ["POS", "NEG", "NEU"];

    public SubmitLabelFeedbackRequestValidator()
    {
        RuleFor(x => x.ReviewText)
            .NotEmpty().WithMessage("Review text is required.")
            .MaximumLength(5000);

        RuleFor(x => x.CorrectedOverall)
            .NotEmpty()
            .Must(v => ValidOveralls.Contains((v ?? "").Trim().ToUpperInvariant()))
            .WithMessage("CorrectedOverall must be POS, NEG, NEU, or MIXED.");

        RuleForEach(x => x.Aspects).ChildRules(aspect =>
        {
            aspect.RuleFor(a => a.Micro).NotEmpty();
            aspect.RuleFor(a => a.Sentiment)
                .NotEmpty()
                .Must(s => ValidSentiments.Contains((s ?? "").Trim().ToUpperInvariant()))
                .WithMessage("Aspect sentiment must be POS, NEG, or NEU.");
        });
    }
}

public sealed class GenerateReplyRequestValidator : AbstractValidator<GenerateReplyRequest>
{
    public GenerateReplyRequestValidator()
    {
        RuleFor(x => x.Text)
            .NotEmpty().WithMessage("Text cannot be empty or whitespace only.")
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Text cannot be empty or whitespace only.")
            .MaximumLength(5000).WithMessage("Text exceeds maximum length of 5000 characters.");

        RuleFor(x => x.Rating)
            .InclusiveBetween(1, 5)
            .When(x => x.Rating.HasValue)
            .WithMessage("Rating must be between 1 and 5.");

        RuleFor(x => x.CustomerName)
            .MaximumLength(120)
            .When(x => !string.IsNullOrWhiteSpace(x.CustomerName));

        RuleFor(x => x.ProductName)
            .MaximumLength(200)
            .When(x => !string.IsNullOrWhiteSpace(x.ProductName));
    }
}
