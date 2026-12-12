using HigenAbsa.Modules.Inference.Application.DTOs;

namespace HigenAbsa.Modules.Inference.Application.Services;

public interface IExcelAnalysisService
{
    Task<ExcelAnalysisResultDto> ProcessExcelStreamAsync(
        Stream stream,
        string fileName,
        bool saveToDb = true,
        Guid? storeId = null);

    Task<ExcelBatchJobStatusDto> EnqueueExcelStreamAsync(
        Stream stream,
        string fileName,
        Guid? storeId = null,
        CancellationToken cancellationToken = default);

    Task<ExcelBatchJobStatusDto?> GetBatchJobStatusAsync(
        Guid batchId,
        CancellationToken cancellationToken = default);

    byte[] GenerateSampleTemplateBytes();
}
