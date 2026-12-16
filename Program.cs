using beatleader_songrec.Api;
using portaBLe.Commands;
using portaBLe.Services;

if (await CommandLine.TryRun(args)) return;

var builder = WebApplication.CreateBuilder(args);
var databases = new DatabaseService(builder.Environment);
await databases.DownloadMissingAsync();
TopScoresCache.DeleteUnlisted(builder.Environment.WebRootPath, databases.GetAvailableDatabases().Select(d => d.FileName));
await databases.UpdateSchemasAsync();

builder.Services.AddSingleton(databases);
builder.Services.AddSingleton<TagVotes>();
builder.Services.AddRazorPages();
#if LOCAL_PAGES
portaBLe.Areas.Local.LocalPages.Add(builder);
#endif
var app = builder.Build();

// What the slowest pages need, read in the background to be ready for the first visitor
portaBLe.AppContext OpenMainDatabase() => databases.CreateContext(databases.GetMainDatabaseFileName());
_ = Task.Run(() => TopScoresCache.TryGetAsync(OpenMainDatabase));
_ = Task.Run(async () =>
{
    using var context = OpenMainDatabase();
    await new DbBeatLeaderClient(context).GetAllRankedMapsAsync();
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();
app.MapRazorPages();
await app.RunAsync();
