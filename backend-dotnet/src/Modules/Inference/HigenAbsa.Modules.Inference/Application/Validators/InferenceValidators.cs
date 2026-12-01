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
