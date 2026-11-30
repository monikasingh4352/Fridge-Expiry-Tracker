using Microsoft.EntityFrameworkCore;

namespace FridgeApi.Data;

// Creates the tables by running the SQL scripts in the Database folder, in file name order (01_, 02_, ...).
// Each script only creates what is missing, so running them on every start is safe.
public static class DatabaseSetup
{
    public static void Run(FridgeDbContext db, ILogger logger)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Database");
        var scripts = Directory.GetFiles(folder, "*.sql").Order(StringComparer.Ordinal).ToList();
        if (scripts.Count == 0)
            throw new InvalidOperationException($"No SQL scripts found in {folder}.");

        foreach (var script in scripts)
        {
            logger.LogInformation("Running database script {Script}", Path.GetFileName(script));
            db.Database.ExecuteSqlRaw(File.ReadAllText(script));
        }
    }
}
