using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QuizIn.Api.Auth;
using QuizIn.Api.Data;
using QuizIn.Api.Models;

namespace QuizIn.Api.Content;

// The JSON shapes below mirror what the mobile app already uses locally
// (category.subcategories = names, category.subjects = { subcategory: [names] }, question.options = [{id,text}]),
// so utils/api.js can switch from AsyncStorage to these endpoints with a thin mapping.
/// <summary>
/// Category as sent by GET /api/categories (same shape the mobile app uses).
/// </summary>
public record CategoryDto(
    int Id, string Name, string? Description, double BackgroundOpacity, int Timer,
    List<string> Subcategories,
    Dictionary<string, List<string>> Subjects,
    Dictionary<string, int> SubjectTimers,
    string? ImageUrl,
    Dictionary<string, string> SubjectImages);

/// <summary>
/// One answer option: Id is a letter (a-d), Text is what the user sees.
/// </summary>
public record OptionDto(string Id, string Text);

/// <summary>Body of POST /api/admin/packs. Subject = null means the pack covers the whole subcategory.</summary>
public record PackInput(string? Name, string? Category, string? Subcategory, string? Subject, string? ProductId, string? PriceText, int FreeLevels);

/// <summary>Body of POST /api/purchases.</summary>
public record PurchaseInput(string? ProductId, string? PurchaseToken);

/// <summary>
/// Question as sent by GET /api/questions. Category / Subcategory / Subject are names, not ids.
/// Locked = true means the question is in a paid pack the user has not bought: text, options and answer are empty
/// (the app only counts these questions to show the lock; the real content never leaves the server).
/// </summary>
public record QuestionDto(
    int Id, string Category, string Subcategory, string? Subject, string Difficulty,
    string QuestionText, List<OptionDto> Options, string CorrectOptionId, string? Explanation, bool Locked = false);

// Request bodies for the admin API. Fields are nullable so missing values can be checked.
public record CategoryInput(string? Name, string? Description, int? TimerMinutes, double? BackgroundOpacity, int? SortOrder);
public record NameInput(string? Name, int? TimerMinutes);
public record QuestionInput(
    string? Category, string? Subcategory, string? Subject, string? Difficulty,
    string? QuestionText, List<OptionDto>? Options, string? CorrectOptionId, string? Explanation);

/// <summary>
/// REST API for categories and questions, plus admin CRUD and CSV / JSON / Excel import.
/// </summary>
public static class ContentEndpoints
{
    // The only difficulty values accepted.
    private static readonly string[] Difficulties = { "easy", "medium", "hard" };
    // JSON settings (camelCase) for the options stored in Question.OptionsJson.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Registers all /api endpoints below. Called once when the app starts.
    public static void MapContent(this IEndpointRouteBuilder app)
    {
        // ---------- Read (any logged-in user) ----------
        var read = app.MapGroup("/api").RequireAuthorization();

        // GET /api/categories. Any logged-in user (401 if not logged in).
        // Returns all categories with subcategory names, subject names, timers and image urls.
        read.MapGet("/categories", async (AppDbContext db) =>
        {
            var cats = await db.Categories.AsNoTracking()
                .Include(c => c.Subcategories).ThenInclude(s => s.Subjects)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
                .ToListAsync();

            return Results.Ok(cats.Select(c => new CategoryDto(
                c.Id, c.Name, c.Description, c.BackgroundOpacity, c.TimerMinutes,
                c.Subcategories.OrderBy(s => s.Id).Select(s => s.Name).ToList(),
                c.Subcategories.Where(s => s.Subjects.Count > 0)
                    .ToDictionary(s => s.Name, s => s.Subjects.OrderBy(x => x.Id).Select(x => x.Name).ToList()),
                c.Subcategories.SelectMany(s => s.Subjects).Where(x => x.TimerMinutes != null)
                    .GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().TimerMinutes!.Value),
                c.ImageUrl,
                c.Subcategories.SelectMany(s => s.Subjects).Where(x => x.ImageUrl != null)
                    .GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().ImageUrl!))));
        });

        // GET /api/questions?category=&subcategory=&subject=&difficulty=. Any logged-in user. All filters are optional.
        // ?subject= (present but empty) -> only questions without a subject; parameter absent -> any subject.
        // Questions of paid packs that the user has not bought come back "masked" (Locked = true, no text / answer).
        read.MapGet("/questions", async (HttpRequest req, AppDbContext db, ClaimsPrincipal user,
            string? category, string? subcategory, string? subject, string? difficulty) =>
        {
            var q = QuestionQuery(db);
            if (!string.IsNullOrEmpty(category)) q = q.Where(x => x.Subcategory!.Category!.Name == category);
            if (!string.IsNullOrEmpty(subcategory)) q = q.Where(x => x.Subcategory!.Name == subcategory);
            if (!string.IsNullOrEmpty(difficulty)) q = q.Where(x => x.Difficulty == difficulty);
            if (req.Query.ContainsKey("subject"))
            {
                if (string.IsNullOrEmpty(subject)) q = q.Where(x => x.SubjectId == null);
                else q = q.Where(x => x.Subject != null && x.Subject.Name == subject);
            }
            // Stable order: the app slices this list into levels of 50
            var list = await q.OrderBy(x => x.Id).ToListAsync();
            // Hide the content of locked questions (admins see everything)
            var locked = await PackAccess.LockedIdsAsync(db, AuthEndpoints.UserId(user), user.IsInRole("Admin"));
            return Results.Ok(list.Select(x => locked.Contains(x.Id) ? ToLockedDto(x) : ToDto(x)));
        });

        // GET /api/packs. Any logged-in user. Returns 200 list of enabled packs:
        // { id, name, category, subcategory, subject, productId, priceText, freeLevels, totalQuestions, owned }.
        // The app uses it to draw the paywall and the lock icons. Error: 401.
        read.MapGet("/packs", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            var uid = AuthEndpoints.UserId(user);
            var owned = uid == null ? new List<int>() : await PackAccess.OwnedPackIdsAsync(db, uid.Value);
            var packs = await db.PaidPacks.AsNoTracking().Include(p => p.Subcategory).ThenInclude(s => s!.Category)
                .Where(p => p.Enabled).OrderBy(p => p.Id).ToListAsync();
            var result = new List<object>();
            foreach (var p in packs)
            {
                var qs = db.Questions.AsNoTracking().Where(x => x.SubcategoryId == p.SubcategoryId);
                if (p.SubjectId != null) qs = qs.Where(x => x.SubjectId == p.SubjectId);
                var subject = p.SubjectId == null ? null
                    : await db.Subjects.Where(s => s.Id == p.SubjectId).Select(s => s.Name).FirstOrDefaultAsync();
                result.Add(new
                {
                    p.Id, p.Name, category = p.Subcategory!.Category!.Name, subcategory = p.Subcategory.Name, subject,
                    p.ProductId, p.PriceText, p.FreeLevels, totalQuestions = await qs.CountAsync(), owned = owned.Contains(p.Id),
                });
            }
            return Results.Ok(result);
        });

        // POST /api/purchases. Any logged-in user. Body: { productId, purchaseToken }.
        // Unlocks the pack for the user. Returns 200 { packId, owned: true }.
        // Errors: 400 invalid_purchase (missing fields), 404 pack_not_found, 409 token_used (token belongs to another user),
        // 400 purchase_not_verified (real Google check not set up yet), 401.
        // Billing:Mode = "Test" (appsettings) accepts tokens that start with "TEST-" so the flow can be tried without Google Play.
        // Billing:Mode = "Play" is reserved for real Google Play verification (added before the Play Store release).
        read.MapPost("/purchases", async (PurchaseInput input, AppDbContext db, ClaimsPrincipal user, IConfiguration cfg, IWebHostEnvironment env) =>
        {
            if (AuthEndpoints.UserId(user) is not Guid uid) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(input.ProductId) || string.IsNullOrWhiteSpace(input.PurchaseToken))
                return Results.BadRequest(new { error = "invalid_purchase" });

            var pack = await db.PaidPacks.FirstOrDefaultAsync(p => p.ProductId == input.ProductId && p.Enabled);
            if (pack == null) return Results.NotFound(new { error = "pack_not_found" });

            // Verify the payment. Only Test mode exists for now.
            // Safety: without a setting, Test mode works only in Development, so production never accepts fake tokens
            var mode = cfg["Billing:Mode"] ?? (env.IsDevelopment() ? "Test" : "Play");
            var ok = mode == "Test" && input.PurchaseToken.StartsWith("TEST-");
            if (!ok) return Results.BadRequest(new { error = "purchase_not_verified" });

            // The same token cannot unlock another account
            var existing = await db.Purchases.FirstOrDefaultAsync(x => x.PurchaseToken == input.PurchaseToken);
            if (existing != null && existing.UserId != uid) return Results.Conflict(new { error = "token_used" });
            if (existing == null)
            {
                // Already owns this pack with another token? Just report success.
                var has = await db.Purchases.AnyAsync(x => x.UserId == uid && x.PaidPackId == pack.Id && x.Status == "Valid");
                if (!has)
                {
                    db.Purchases.Add(new Purchase { UserId = uid, PaidPackId = pack.Id, ProductId = pack.ProductId, PurchaseToken = input.PurchaseToken });
                    await db.SaveChangesAsync();
                }
            }
            else if (existing.Status != "Valid")
            {
                existing.Status = "Valid"; // token came back valid again
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { packId = pack.Id, owned = true });
        });

        // ---------- Admin ----------
        var admin = app.MapGroup("/api/admin").RequireAuthorization("Admin");

        // POST /api/admin/categories. Admin only (401 / 403 otherwise). 400 name_required, 409 category_exists. Returns { id }.
        admin.MapPost("/categories", async (CategoryInput input, AppDbContext db) =>
        {
            var name = input.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return Results.BadRequest(new { error = "name_required" });
            if (await db.Categories.AnyAsync(c => c.Name == name)) return Results.Conflict(new { error = "category_exists" });
            var cat = new Category
            {
                Name = name,
                Description = input.Description?.Trim(),
                TimerMinutes = input.TimerMinutes ?? 5,
                BackgroundOpacity = input.BackgroundOpacity ?? 0.85,
                SortOrder = input.SortOrder ?? 0,
            };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = cat.Id });
        });

        // PUT /api/admin/categories/{id}. Admin only. Only the fields that are sent are changed. 404 not found, 409 category_exists. Returns 204.
        admin.MapPut("/categories/{id:int}", async (int id, CategoryInput input, AppDbContext db) =>
        {
            var cat = await db.Categories.FindAsync(id);
            if (cat == null) return Results.NotFound();
            var name = input.Name?.Trim();
            if (!string.IsNullOrEmpty(name) && name != cat.Name)
            {
                if (await db.Categories.AnyAsync(c => c.Name == name)) return Results.Conflict(new { error = "category_exists" });
                cat.Name = name;
            }
            if (input.Description != null) cat.Description = input.Description.Trim();
            if (input.TimerMinutes != null) cat.TimerMinutes = input.TimerMinutes.Value;
            if (input.BackgroundOpacity != null) cat.BackgroundOpacity = input.BackgroundOpacity.Value;
            if (input.SortOrder != null) cat.SortOrder = input.SortOrder.Value;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // POST /api/admin/packs. Admin only. Body: PackInput { name, category, subcategory, subject?, productId, priceText, freeLevels }.
        // Creates a paid pack. Returns 200 { id }. Errors: 400 invalid_pack (missing name / productId, bad freeLevels),
        // 404 subcategory_not_found, 404 subject_not_found, 409 product_exists.
        admin.MapPost("/packs", async (PackInput input, AppDbContext db) =>
        {
            if (string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.ProductId)
                || input.FreeLevels < 0 || input.FreeLevels > 50) return Results.BadRequest(new { error = "invalid_pack" });
            var sub = await db.Subcategories.FirstOrDefaultAsync(s => s.Name == input.Subcategory && s.Category!.Name == input.Category);
            if (sub == null) return Results.NotFound(new { error = "subcategory_not_found" });
            int? subjectId = null;
            if (!string.IsNullOrEmpty(input.Subject))
            {
                subjectId = await db.Subjects.Where(s => s.SubcategoryId == sub.Id && s.Name == input.Subject)
                    .Select(s => (int?)s.Id).FirstOrDefaultAsync();
                if (subjectId == null) return Results.NotFound(new { error = "subject_not_found" });
            }
            var productId = input.ProductId.Trim();
            if (await db.PaidPacks.AnyAsync(p => p.ProductId == productId)) return Results.Conflict(new { error = "product_exists" });
            var pack = new PaidPack
            {
                Name = input.Name.Trim(), SubcategoryId = sub.Id, SubjectId = subjectId, ProductId = productId,
                PriceText = (input.PriceText ?? "").Trim(), FreeLevels = input.FreeLevels,
            };
            db.PaidPacks.Add(pack);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = pack.Id });
        });

        // DELETE /api/admin/packs/{id}. Admin only. 404 if not found, 204 on success. Purchases of the pack are removed too.
        admin.MapDelete("/packs/{id:int}", async (int id, AppDbContext db) =>
        {
            var pack = await db.PaidPacks.FindAsync(id);
            if (pack == null) return Results.NotFound();
            db.PaidPacks.Remove(pack);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // DELETE /api/admin/categories/{id}. Admin only. 404 if not found, 204 on success.
        admin.MapDelete("/categories/{id:int}", async (int id, AppDbContext db) =>
        {
            var cat = await db.Categories.FindAsync(id);
            if (cat == null) return Results.NotFound();
            db.Categories.Remove(cat); // subcategories, subjects, questions, progress cascade in the database
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // POST /api/admin/categories/{categoryId}/subcategories. Admin only. 400 name_required, 404 category not found, 409 subcategory_exists.
        admin.MapPost("/categories/{categoryId:int}/subcategories", async (int categoryId, NameInput input, AppDbContext db) =>
        {
            var name = input.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return Results.BadRequest(new { error = "name_required" });
            if (!await db.Categories.AnyAsync(c => c.Id == categoryId)) return Results.NotFound();
            if (await db.Subcategories.AnyAsync(s => s.CategoryId == categoryId && s.Name == name))
                return Results.Conflict(new { error = "subcategory_exists" });
            var sub = new Subcategory { CategoryId = categoryId, Name = name };
            db.Subcategories.Add(sub);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = sub.Id });
        });

        // DELETE /api/admin/subcategories/{id}. Admin only. 404 if not found, 204 on success.
        admin.MapDelete("/subcategories/{id:int}", async (int id, AppDbContext db) =>
        {
            var sub = await db.Subcategories.FindAsync(id);
            if (sub == null) return Results.NotFound();
            db.Subcategories.Remove(sub);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // POST /api/admin/subcategories/{subcategoryId}/subjects. Admin only. 400 name_required, 404 subcategory not found, 409 subject_exists.
        admin.MapPost("/subcategories/{subcategoryId:int}/subjects", async (int subcategoryId, NameInput input, AppDbContext db) =>
        {
            var name = input.Name?.Trim();
            if (string.IsNullOrEmpty(name)) return Results.BadRequest(new { error = "name_required" });
            if (!await db.Subcategories.AnyAsync(s => s.Id == subcategoryId)) return Results.NotFound();
            if (await db.Subjects.AnyAsync(s => s.SubcategoryId == subcategoryId && s.Name == name))
                return Results.Conflict(new { error = "subject_exists" });
            var subject = new Subject { SubcategoryId = subcategoryId, Name = name, TimerMinutes = input.TimerMinutes };
            db.Subjects.Add(subject);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = subject.Id });
        });

        // DELETE /api/admin/subjects/{id}. Admin only. 404 if not found, 204 on success.
        admin.MapDelete("/subjects/{id:int}", async (int id, AppDbContext db) =>
        {
            if (!await db.Subjects.AnyAsync(s => s.Id == id)) return Results.NotFound();
            // Subject links are NoAction in the database, so remove dependants first
            await db.Questions.Where(q => q.SubjectId == id).ExecuteDeleteAsync();
            await db.LevelProgress.Where(p => p.SubjectId == id).ExecuteDeleteAsync();
            await db.Subjects.Where(s => s.Id == id).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        // POST /api/admin/questions. Admin only. 400 with an error code when the input is not valid or the location does not exist. Returns { id }.
        admin.MapPost("/questions", async (QuestionInput input, AppDbContext db) =>
        {
            var error = Validate(input);
            if (error != null) return Results.BadRequest(new { error });

            // create: false -> the category / subcategory / subject must already exist (else 400 *_not_found).
            var target = await Resolve(db, input.Category!, input.Subcategory!, input.Subject, create: false);
            if (target.Error != null) return Results.BadRequest(new { error = target.Error });

            var question = new Question
            {
                SubcategoryId = target.Subcategory!.Id,
                SubjectId = target.Subject?.Id,
                Difficulty = input.Difficulty!.ToLowerInvariant(),
                QuestionText = input.QuestionText!.Trim(),
                OptionsJson = JsonSerializer.Serialize(input.Options, Json),
                CorrectOptionId = input.CorrectOptionId!,
                Explanation = input.Explanation?.Trim(),
            };
            db.Questions.Add(question);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = question.Id });
        });

        // PUT /api/admin/questions/{id}. Admin only. 404 if not found, 400 with an error code if not valid, 204 on success. The location is not changed.
        admin.MapPut("/questions/{id:int}", async (int id, QuestionInput input, AppDbContext db) =>
        {
            var question = await db.Questions.FindAsync(id);
            if (question == null) return Results.NotFound();
            // requireTarget: false because category / subcategory are not needed to edit an existing question.
            var error = Validate(input, requireTarget: false);
            if (error != null) return Results.BadRequest(new { error });

            question.Difficulty = input.Difficulty!.ToLowerInvariant();
            question.QuestionText = input.QuestionText!.Trim();
            question.OptionsJson = JsonSerializer.Serialize(input.Options, Json);
            question.CorrectOptionId = input.CorrectOptionId!;
            question.Explanation = input.Explanation?.Trim();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // DELETE /api/admin/questions/{id}. Admin only. 404 if not found, 204 on success.
        admin.MapDelete("/questions/{id:int}", async (int id, AppDbContext db) =>
        {
            var deleted = await db.Questions.Where(q => q.Id == id).ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        // POST /api/admin/import/csv?category=&subcategory=&subject=&difficulty=. Admin only. 400 with an error code, or 200 { added, skipped }.
        // Body = raw CSV text. Columns: id, question, A, B, C, D, correct answer (A-D, 1-4 or the answer text), explanation
        admin.MapPost("/import/csv", async (HttpRequest req, AppDbContext db,
            string category, string subcategory, string? subject, string? difficulty) =>
        {
            using var reader = new StreamReader(req.Body);
            var csv = await reader.ReadToEndAsync();
            var result = await ImportCsvAsync(db, csv, category, subcategory, subject, difficulty ?? "easy");
            return result.Error != null
                ? Results.BadRequest(new { error = result.Error })
                : Results.Ok(new { added = result.Added, skipped = result.Skipped });
        });

        // POST /api/admin/import/json?category=&subcategory=&subject=&difficulty=. Admin only. Body = JSON text. Same answers as the CSV import.
        admin.MapPost("/import/json", async (HttpRequest req, AppDbContext db,
            string category, string subcategory, string? subject, string? difficulty) =>
        {
            using var reader = new StreamReader(req.Body);
            var body = await reader.ReadToEndAsync();
            var result = await ImportJsonAsync(db, body, category, subcategory, subject, difficulty ?? "easy");
            return result.Error != null
                ? Results.BadRequest(new { error = result.Error })
                : Results.Ok(new { added = result.Added, skipped = result.Skipped });
        });
    }

    // Result of an import: Added = saved count, Skipped = one message per bad row, Error = code when nothing was done.
    public record ImportResult(int Added, List<string> Skipped, string? Error);

    // JSON body: an array of { questionText, options: [{id,text}], correctOptionId, explanation } (same as the app's old JSON import)
    public static async Task<ImportResult> ImportJsonAsync(
        AppDbContext db, string json, string category, string subcategory, string? subject, string difficulty)
    {
        var diff = difficulty.ToLowerInvariant();
        if (!Difficulties.Contains(diff)) return new ImportResult(0, new List<string>(), "invalid_difficulty");

        List<QuestionInput>? items;
        try { items = JsonSerializer.Deserialize<List<QuestionInput>>(json, Json); }
        catch (JsonException) { return new ImportResult(0, new List<string>(), "invalid_json"); }
        if (items == null || items.Count == 0) return new ImportResult(0, new List<string>(), "json_empty");

        var valid = new List<QuestionInput>();
        var skipped = new List<string>();
        // Validate every item. Bad items are skipped with a message; good items are saved together.
        for (var i = 0; i < items.Count; i++)
        {
            // The difficulty chosen for the whole import replaces the item's own value.
            var item = items[i] with { Difficulty = diff };
            var error = Validate(item, requireTarget: false);
            if (error != null) { skipped.Add($"Item {i + 1}: {error}"); continue; }
            valid.Add(item);
        }
        if (valid.Count == 0) return new ImportResult(0, skipped, null);

        // create: true -> missing category / subcategory / subject are created.
        var target = await Resolve(db, category, subcategory, subject, create: true);
        if (target.Error != null) return new ImportResult(0, skipped, target.Error);

        db.Questions.AddRange(valid.Select(item => new Question
        {
            SubcategoryId = target.Subcategory!.Id,
            SubjectId = target.Subject?.Id,
            Difficulty = diff,
            QuestionText = item.QuestionText!.Trim(),
            OptionsJson = JsonSerializer.Serialize(item.Options, Json),
            CorrectOptionId = item.CorrectOptionId!,
            Explanation = string.IsNullOrWhiteSpace(item.Explanation) ? null : item.Explanation.Trim(),
        }));
        await db.SaveChangesAsync();
        return new ImportResult(valid.Count, skipped, null);
    }

    // Shared by the API endpoint and the admin web page.
    public static Task<ImportResult> ImportCsvAsync(
        AppDbContext db, string csv, string category, string subcategory, string? subject, string difficulty)
        => ImportRowsAsync(db, CsvParser.Parse(csv), category, subcategory, subject, difficulty);

    // .xlsx: first worksheet, same columns as the CSV (id, question, A, B, C, D, answer, explanation)
    public static Task<ImportResult> ImportXlsxAsync(
        AppDbContext db, Stream xlsx, string category, string subcategory, string? subject, string difficulty)
    {
        List<List<string>> rows;
        try { rows = XlsxReader.ReadFirstSheet(xlsx); }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or IOException)
        {
            return Task.FromResult(new ImportResult(0, new List<string>(), "invalid_xlsx"));
        }
        return ImportRowsAsync(db, rows, category, subcategory, subject, difficulty);
    }

    // Common import for CSV and Excel rows. Rows with a problem are skipped, the others are saved.
    private static async Task<ImportResult> ImportRowsAsync(
        AppDbContext db, List<List<string>> allRows, string category, string subcategory, string? subject, string difficulty)
    {
        var diff = difficulty.ToLowerInvariant();
        if (!Difficulties.Contains(diff)) return new ImportResult(0, new List<string>(), "invalid_difficulty");

        // Ignore rows where every cell is empty.
        var rows = allRows.Where(r => r.Any(c => c != "")).ToList();
        if (rows.Count == 0) return new ImportResult(0, new List<string>(), "file_empty");

        var target = await Resolve(db, category, subcategory, subject, create: true);
        if (target.Error != null) return new ImportResult(0, new List<string>(), target.Error);

        // Header detection: the first row is a header if it has names like id, question, answer or explanation. A header row is skipped.
        var first = rows[0];
        var c0 = first[0].Trim().ToLowerInvariant();
        var c1 = first.Count > 1 ? first[1].Trim().ToLowerInvariant() : "";
        var isHeader = c0 is "id" or "s.no" or "sno" || c0.Contains("serial") || c1.Contains("question")
            || first.Any(c => c.Trim().ToLowerInvariant() is "answer" or "explanation");

        var added = new List<Question>();
        var skipped = new List<string>();
        var letters = new[] { "a", "b", "c", "d" };
        // Columns: 0 id, 1 question, 2-5 options A-D, 6 correct answer, 7 explanation.
        for (var i = isHeader ? 1 : 0; i < rows.Count; i++)
        {
            var row = rows[i];
            string Col(int n) => n < row.Count ? row[n].Trim() : "";
            // A row needs at least 6 columns and non-empty id, question, A, B and answer.
            if (row.Count < 6) { skipped.Add($"Row {i + 1}: missing columns"); continue; }
            if (Col(0) == "" || Col(1) == "" || Col(2) == "" || Col(3) == "" || Col(6) == "")
            { skipped.Add($"Row {i + 1}: missing required fields"); continue; }

            // Empty option cells are dropped. Option ids stay a-d by column.
            var options = new List<OptionDto>();
            for (var k = 0; k < 4; k++)
                if (Col(2 + k) != "") options.Add(new OptionDto(letters[k], Col(2 + k)));

            // The answer can be a letter, a number or the option text.
            var correct = MatchCorrect(Col(6), Col(2), Col(3), Col(4), Col(5));
            if (correct == null || !options.Any(o => o.Id == correct))
            { skipped.Add($"Row {i + 1}: correct answer not recognised"); continue; }

            added.Add(new Question
            {
                SubcategoryId = target.Subcategory!.Id,
                SubjectId = target.Subject?.Id,
                Difficulty = diff,
                QuestionText = Col(1),
                OptionsJson = JsonSerializer.Serialize(options, Json),
                CorrectOptionId = correct,
                Explanation = Col(7) == "" ? null : Col(7),
            });
        }

        // Save all good rows in one go.
        db.Questions.AddRange(added);
        await db.SaveChangesAsync();
        return new ImportResult(added.Count, skipped, null);
    }

    // ---------- helpers ----------
    // Questions with Subcategory, Category and Subject loaded (read only). Also used by the admin reports page.
    internal static IQueryable<Question> QuestionQuery(AppDbContext db) =>
        db.Questions.AsNoTracking()
            .Include(x => x.Subcategory).ThenInclude(s => s!.Category)
            .Include(x => x.Subject);

    // Converts a database question to the API shape (options JSON text -> list).
    internal static QuestionDto ToDto(Question q) => new(
        q.Id, q.Subcategory!.Category!.Name, q.Subcategory.Name, q.Subject?.Name, q.Difficulty,
        q.QuestionText,
        JsonSerializer.Deserialize<List<OptionDto>>(q.OptionsJson, Json) ?? new List<OptionDto>(),
        q.CorrectOptionId, q.Explanation);

    // Same as ToDto but without the content: used for locked (unpaid) questions.
    // Id and position stay the same so the app can still cut levels correctly.
    internal static QuestionDto ToLockedDto(Question q) => new(
        q.Id, q.Subcategory!.Category!.Name, q.Subcategory.Name, q.Subject?.Name, q.Difficulty,
        "", new List<OptionDto>(), "", null, true);

    // Returns an error code (for the API answer) or null when the question is valid.
    private static string? Validate(QuestionInput i, bool requireTarget = true)
    {
        if (requireTarget && (string.IsNullOrWhiteSpace(i.Category) || string.IsNullOrWhiteSpace(i.Subcategory))) return "category_required";
        if (string.IsNullOrWhiteSpace(i.QuestionText)) return "question_required";
        if (i.Difficulty == null || !Difficulties.Contains(i.Difficulty.ToLowerInvariant())) return "invalid_difficulty";
        if (i.Options == null || i.Options.Count < 2 || i.Options.Count > 4) return "options_2_to_4";
        if (i.Options.Any(o => string.IsNullOrWhiteSpace(o.Id) || string.IsNullOrWhiteSpace(o.Text))) return "option_empty";
        if (i.Options.Select(o => o.Id).Distinct().Count() != i.Options.Count) return "option_ids_must_be_unique";
        if (string.IsNullOrEmpty(i.CorrectOptionId) || !i.Options.Any(o => o.Id == i.CorrectOptionId)) return "correct_option_invalid";
        return null;
    }

    // Turns an answer (A-D, 1-4 or the text of an option) into an option id a-d. Returns null when nothing matches.
    internal static string? MatchCorrect(string answer, string a, string b, string c, string d)
    {
        var key = answer.Trim().ToUpperInvariant();
        switch (key)
        {
            case "A": case "1": return "a";
            case "B": case "2": return "b";
            case "C": case "3": return "c";
            case "D": case "4": return "d";
        }
        var text = answer.Trim().ToLowerInvariant();
        var opts = new[] { a, b, c, d };
        for (var i = 0; i < 4; i++)
            if (opts[i] != "" && opts[i].ToLowerInvariant() == text) return "abcd"[i].ToString();
        return null; // unlike the old local importer, never guess "a"
    }

    // Result of Resolve: the found / created subcategory and subject, or an error code.
    internal record Target(Subcategory? Subcategory, Subject? Subject, string? Error);

    // Finds category > subcategory > subject by name. With create=true, missing ones are created.
    internal static async Task<Target> Resolve(AppDbContext db, string category, string subcategory, string? subject, bool create)
    {
        category = category.Trim();
        subcategory = subcategory.Trim();
        var subjectName = string.IsNullOrWhiteSpace(subject) || subject.Trim().ToLowerInvariant() == "none" ? null : subject.Trim();

        var cat = await db.Categories.FirstOrDefaultAsync(c => c.Name == category);
        if (cat == null)
        {
            if (!create) return new Target(null, null, "category_not_found");
            cat = new Category { Name = category };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();
        }

        var sub = await db.Subcategories.FirstOrDefaultAsync(s => s.CategoryId == cat.Id && s.Name == subcategory);
        if (sub == null)
        {
            if (!create) return new Target(null, null, "subcategory_not_found");
            sub = new Subcategory { CategoryId = cat.Id, Name = subcategory };
            db.Subcategories.Add(sub);
            await db.SaveChangesAsync();
        }

        Subject? subj = null;
        if (subjectName != null)
        {
            subj = await db.Subjects.FirstOrDefaultAsync(s => s.SubcategoryId == sub.Id && s.Name == subjectName);
            if (subj == null)
            {
                if (!create) return new Target(null, null, "subject_not_found");
                subj = new Subject { SubcategoryId = sub.Id, Name = subjectName };
                db.Subjects.Add(subj);
                await db.SaveChangesAsync();
            }
        }
        return new Target(sub, subj, null);
    }
}
