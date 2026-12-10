using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.Security.Application.Contracts;

public class SecurityUserLookupService(SecurityDbContext dbContext) : IUserLookupContract
{
    public async Task<UserContractDto?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.SystemUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        return user is null ? null : new UserContractDto(user.Id, user.FullName, user.Email, user.Role, user.IsActive);
    }

    public async Task<UserContractDto?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.SystemUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower(), cancellationToken);

        return user is null ? null : new UserContractDto(user.Id, user.FullName, user.Email, user.Role, user.IsActive);
    }

    public async Task<Dictionary<Guid, UserContractDto>> GetByIdsAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return [];

        return await dbContext.SystemUsers
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new UserContractDto(u.Id, u.FullName, u.Email, u.Role, u.IsActive))
            .ToDictionaryAsync(u => u.UserId, cancellationToken);
    }

    public async Task<List<UserContractDto>> GetActiveUsersByRolesAsync(
        IEnumerable<string> roles, CancellationToken cancellationToken = default)
    {
        var roleList = roles.Select(r => r.ToUpperInvariant()).Distinct().ToList();
        return await dbContext.SystemUsers
            .AsNoTracking()
            .Where(u => u.IsActive && roleList.Contains(u.Role))
            .Select(u => new UserContractDto(u.Id, u.FullName, u.Email, u.Role, u.IsActive))
            .ToListAsync(cancellationToken);
    }
}
