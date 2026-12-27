using Fraternitas.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fraternitas.Services;

public static class WeeklyFormationEndpoints
{
    public static void MapWeeklyFormationEndpoints(this WebApplication app)
    {
        app.MapPost("/weekly/edit", async (HttpContext context, IAntiforgery antiforgery,
            UserManager<Member> users, IDbContextFactory<FraternityDb> factory) =>
        {
            if (!context.Request.HasFormContentType) return Results.BadRequest();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }

            var member = await users.GetUserAsync(context.User);
            if (member is null || member.GroupId != 1 || !await users.IsInRoleAsync(member, "Admin"))
                return Results.Forbid();

            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            var key = form["week"].ToString();
            var theme = form["theme"].ToString().Trim();
            var practice = form["practice"].ToString().Trim();
            if (key.Length != 10 || theme.Length is < 1 or > 200 || practice.Length is < 1 or > 1000)
                return Results.BadRequest("Enter a valid theme and spiritual practice.");
            await using var db = await factory.CreateDbContextAsync(context.RequestAborted);
            var week = await db.WeeklyFormations.SingleOrDefaultAsync(w => w.WeekStart == key, context.RequestAborted);
            if (week is null) return Results.NotFound();
            week.Theme = theme;
            week.Practice = practice;
            await db.SaveChangesAsync(context.RequestAborted);
            return Results.Redirect("/weekly?week=" + Uri.EscapeDataString(key));
        }).RequireAuthorization(policy => policy.RequireRole("Admin"));
    }
}
