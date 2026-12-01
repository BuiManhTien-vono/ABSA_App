using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HigenAbsa.WebApi.Filters;

/// <summary>
/// Bộ lọc tự động thực thi FluentValidation cho các tham số DTO của Controller trước khi vào Action.
/// Trả về HTTP 400 theo chuẩn RFC 7807 kèm trường `detail` tương thích với Frontend hiện tại.
/// </summary>
public sealed class FluentValidationActionFilter(IServiceProvider serviceProvider) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var (_, argument) in context.ActionArguments)
        {
            if (argument is null)
                continue;

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (serviceProvider.GetService(validatorType) is not IValidator validator)
                continue;

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);
            if (!result.IsValid)
            {
                var errors = result.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

                var firstMessage = result.Errors.FirstOrDefault()?.ErrorMessage ?? "Validation failed.";

                context.Result = new BadRequestObjectResult(new
                {
                    type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                    title = "Validation Error",
                    status = StatusCodes.Status400BadRequest,
                    detail = firstMessage,
                    errors
                });
                return;
            }
        }

        await next();
    }
}
