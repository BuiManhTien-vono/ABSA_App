using Microsoft.Extensions.Diagnostics.HealthChecks;
using HigenAbsa.Modules.Inference.Application.Services;

namespace HigenAbsa.WebApi.Health;

/// <summary>
/// Kiểm tra trạng thái sẵn sàng thực tế của mô hình ONNX ViSoBERT-ABSA và hàng đợi lưu trữ nền.
/// </summary>
public sealed class OnnxModelHealthCheck(
    IServiceProvider serviceProvider) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var bundle = serviceProvider.GetService<ModelBundle>();
            var queue = serviceProvider.GetService<IPredictionPersistenceQueue>();

            if (bundle == null || !bundle.IsReady)
            {
                return Task.FromResult(HealthCheckResult.Unhealthy("ONNX ModelBundle is not loaded or disposed."));
            }

            var data = new Dictionary<string, object>
            {
                ["model_name"] = bundle.ModelName,
                ["precision"] = bundle.ModelPrecision,
                ["model_size_mb"] = bundle.ModelFileSizeMb,
                ["max_length"] = bundle.MaxLength,
                ["queue_pending"] = queue?.PendingCount ?? 0
            };

            return Task.FromResult(HealthCheckResult.Healthy("ONNX model is loaded and ready.", data));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("ONNX ModelBundle failed to initialize.", ex));
        }
    }
}
