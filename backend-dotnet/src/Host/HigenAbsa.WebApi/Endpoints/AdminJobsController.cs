using HigenAbsa.SharedKernel.Jobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HigenAbsa.WebApi.Endpoints;

[ApiController]
[Route("api/v1/admin/jobs")]
[Authorize(Roles = "ADMIN,SUPER_ADMIN")]
public sealed class AdminJobsController(IBackgroundJobTrigger jobTrigger) : ControllerBase
{
    [HttpGet]
    public IActionResult ListJobs()
    {
        return Ok(new { jobs = jobTrigger.JobNames });
    }

    [HttpPost("{jobName}/trigger")]
    public async Task<IActionResult> TriggerJob(
        string jobName,
        [FromQuery] bool wait = false,
        CancellationToken ct = default)
    {
        if (!BackgroundJobNames.All.Contains(jobName, StringComparer.Ordinal))
        {
            return NotFound(new { detail = $"Unknown job '{jobName}'." });
        }

        if (wait)
        {
            var job = HttpContext.RequestServices.GetServices<IBackgroundJob>()
                .FirstOrDefault(j => string.Equals(j.Name, jobName, StringComparison.Ordinal));
            if (job == null)
            {
                return NotFound(new { detail = $"Job '{jobName}' is not registered." });
            }

            var processed = await job.RunAsync(ct);
            return Ok(new { job = jobName, executed = true, processed });
        }

        var triggered = await jobTrigger.TriggerAsync(jobName, ct);
        return Ok(new { job = jobName, triggered });
    }
}
