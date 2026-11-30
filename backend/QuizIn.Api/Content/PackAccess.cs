using Microsoft.EntityFrameworkCore;
using QuizIn.Api.Data;

namespace QuizIn.Api.Content;

/// <summary>
/// Decides which questions are LOCKED for a user (paid packs).
/// Rule: a question is locked when it is inside an enabled pack, the user does not own that pack,
/// and it is beyond the free preview. Free preview = the first FreeLevels x QuestionsPerLevel questions
/// of EACH difficulty in the pack (questions ordered by Id, the same order the app uses to cut levels).
/// Locked questions are never sent to the app with their text or answer (see ContentEndpoints.ToLockedDto).
/// </summary>
public static class PackAccess
{
    /// <summary>
    /// Ids of the locked questions for this user. Admins and users who own every pack get an empty set.
    /// userId = null means "a user who bought nothing" (used for the Daily Challenge, so everybody gets the same questions).
    /// </summary>
    public static async Task<HashSet<int>> LockedIdsAsync(AppDbContext db, Guid? userId, bool isAdmin = false)
    {
        var locked = new HashSet<int>();
        if (isAdmin) return locked;

        var packs = await db.PaidPacks.AsNoTracking().Where(p => p.Enabled).ToListAsync();
        if (packs.Count == 0) return locked;

        // Packs this user already owns (Revoked purchases do not count)
        var owned = userId == null
            ? new HashSet<int>()
            : (await db.Purchases.AsNoTracking().Where(x => x.UserId == userId && x.Status == "Valid")
                .Select(x => x.PaidPackId).ToListAsync()).ToHashSet();

        var perLevel = (await GameSettingsStore.LoadAsync(db)).QuestionsPerLevel;

        foreach (var pack in packs.Where(p => !owned.Contains(p.Id)))
        {
            // All questions of the pack, oldest first, with their difficulty
            var q = db.Questions.AsNoTracking().Where(x => x.SubcategoryId == pack.SubcategoryId);
            if (pack.SubjectId != null) q = q.Where(x => x.SubjectId == pack.SubjectId);
            var rows = await q.OrderBy(x => x.Id).Select(x => new { x.Id, x.Difficulty }).ToListAsync();

            var free = Math.Max(0, pack.FreeLevels) * perLevel;
            foreach (var group in rows.GroupBy(r => r.Difficulty))
                foreach (var row in group.Skip(free)) locked.Add(row.Id); // everything after the free preview
        }
        return locked;
    }

    /// <summary>Ids of the packs the user owns (Valid purchases).</summary>
    public static async Task<List<int>> OwnedPackIdsAsync(AppDbContext db, Guid userId) =>
        await db.Purchases.AsNoTracking().Where(x => x.UserId == userId && x.Status == "Valid")
            .Select(x => x.PaidPackId).Distinct().ToListAsync();
}
