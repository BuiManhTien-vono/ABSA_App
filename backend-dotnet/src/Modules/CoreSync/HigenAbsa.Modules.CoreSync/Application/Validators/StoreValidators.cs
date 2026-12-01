using FluentValidation;
using HigenAbsa.Modules.CoreSync.Application.DTOs;

namespace HigenAbsa.Modules.CoreSync.Application.Validators;

public sealed class CreateStoreRequestValidator : AbstractValidator<CreateStoreRequest>
{
    public CreateStoreRequestValidator()
    {
        RuleFor(x => x.PlatformId).GreaterThan(0);
        RuleFor(x => x.StoreName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.StoreCodeOnPlatform).NotEmpty().MaximumLength(100);
    }
}

public sealed class UpdateStoreRequestValidator : AbstractValidator<UpdateStoreRequest>
{
    public UpdateStoreRequestValidator()
    {
        RuleFor(x => x.StoreName).MaximumLength(200).When(x => x.StoreName != null);
        RuleFor(x => x.StoreCodeOnPlatform).MaximumLength(100).When(x => x.StoreCodeOnPlatform != null);
        RuleFor(x => x.Status).MaximumLength(30).When(x => x.Status != null);
    }
}
