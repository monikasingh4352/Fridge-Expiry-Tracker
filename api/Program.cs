using System.Security.Claims;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using FridgeApi.Data;
using FridgeApi.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The database connection string is kept in Azure Key Vault (only this one secret is read).
// Locally this signs in with your `az login`; when hosted in Azure it uses the app's managed identity.
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
    {
        ExcludeManagedIdentityCredential = builder.Environment.IsDevelopment()
    });
    var secretName = builder.Configuration["KeyVault:ConnectionStringSecret"] ?? "Fridge";
    var secret = new SecretClient(new Uri(keyVaultUri), credential).GetSecret(secretName).Value;
    builder.Configuration["ConnectionStrings:Fridge"] = FridgeKeyVaultSecrets.ToSqlClientConnectionString(secret.Value);
}

// Database: Azure SQL. ConnectionStrings:Fridge comes from Key Vault (above); it is never stored in the project files.
var connectionString = builder.Configuration.GetConnectionString("Fridge")
    ?? throw new InvalidOperationException(
        "Connection string 'Fridge' is missing. Check that KeyVault:Uri is set and that you are logged in with 'az login'.");
builder.Services.AddDbContext<FridgeDbContext>(options => options.UseSqlServer(connectionString));

// Login: after a successful login the browser gets a secure cookie that it sends with every request.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "fridge.auth";
        options.Cookie.HttpOnly = true;                 // JavaScript cannot read the cookie
        options.Cookie.SameSite = SameSiteMode.Strict;  // not sent from other websites
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        // This is an API: answer 401/403 instead of redirecting to a login page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Create any missing Fridge tables and categories by running the SQL scripts in api/Database.
using (var scope = app.Services.CreateScope())
{
    DatabaseSetup.Run(scope.ServiceProvider.GetRequiredService<FridgeDbContext>(), app.Logger);
}

// When hosted, the built React UI is in wwwroot; serve it from the same address as the API.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

static DateOnly Today() => DateOnly.FromDateTime(DateTime.Today);

// Id of the logged-in user (from the login cookie).
static int CurrentUserId(ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

// Category names from the categories table, in their original order.
static Task<List<string>> CategoryNamesAsync(FridgeDbContext db) =>
    db.Categories.AsNoTracking().OrderBy(c => c.Id).Select(c => c.Name).ToListAsync();

static Task SignInAsync(HttpContext http, User user)
{
    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Name),
        new Claim(ClaimTypes.Email, user.Email)
    };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
}

var auth = app.MapGroup("/api/auth");

// POST /api/auth/register: create an account and log in.
auth.MapPost("/register", async (RegisterRequest request, FridgeDbContext db, HttpContext http) =>
{
    var errors = request.Validate();
    if (errors.Count > 0)
        return Results.ValidationProblem(errors);

    var email = request.NormalizedEmail;
    if (await db.Users.AnyAsync(u => u.Email == email))
        return Results.ValidationProblem(
            new Dictionary<string, string[]> { ["email"] = ["An account with this email already exists."] },
            statusCode: StatusCodes.Status409Conflict);

    var user = new User
    {
        Name = request.Name!.Trim(),
        Phone = request.Phone!.Trim(),
        Email = email,
        PasswordHash = PasswordHashing.Hash(request.Password!),
        CreatedOn = DateTime.UtcNow
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();

    await SignInAsync(http, user);
    return Results.Ok(new UserResponse(user.Name, user.Email));
});

// POST /api/auth/login: check email and password, then log in.
auth.MapPost("/login", async (LoginRequest request, FridgeDbContext db, HttpContext http) =>
{
    var email = request.NormalizedEmail;
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    // Same message whether the email or the password is wrong, so nobody can find out which emails exist.
    if (user is null || string.IsNullOrEmpty(request.Password)
        || !PasswordHashing.Verify(request.Password, user.PasswordHash))
        return Results.ValidationProblem(
            new Dictionary<string, string[]> { ["login"] = ["Email or password is wrong."] },
            statusCode: StatusCodes.Status401Unauthorized);

    await SignInAsync(http, user);
    return Results.Ok(new UserResponse(user.Name, user.Email));
});

// POST /api/auth/logout: remove the login cookie.
auth.MapPost("/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.NoContent();
});

// GET /api/auth/me: who is logged in (401 if nobody).
auth.MapGet("/me", (ClaimsPrincipal user) =>
        new UserResponse(user.FindFirstValue(ClaimTypes.Name) ?? "", user.FindFirstValue(ClaimTypes.Email)!))
    .RequireAuthorization();

// GET /api/categories: the list of categories the user can pick from.
app.MapGet("/api/categories", (FridgeDbContext db) => CategoryNamesAsync(db)).RequireAuthorization();

// Everything under /api/items needs a logged-in user.
var items = app.MapGroup("/api/items").RequireAuthorization();

// GET /api/items: the logged-in user's items, the ones that expire first at the top.
items.MapGet("/", async (FridgeDbContext db, ClaimsPrincipal user) =>
{
    var today = Today();
    var userId = CurrentUserId(user);
    var all = await db.FoodItems.AsNoTracking().Where(i => i.UserId == userId).ToListAsync();
    return all
        .OrderBy(i => i.ExpiryDate)
        .ThenBy(i => i.Name)
        .Select(i => FoodItemResponse.From(i, today));
});

// POST /api/items: add a new item for the logged-in user.
items.MapPost("/", async (CreateFoodItemRequest request, FridgeDbContext db, ClaimsPrincipal user) =>
{
    var categories = await CategoryNamesAsync(db);
    var errors = request.Validate(categories);
    if (errors.Count > 0)
        return Results.ValidationProblem(errors);

    var today = Today();
    var item = new FoodItem
    {
        Name = request.Name!.Trim(),
        Quantity = request.Quantity ?? 1,
        Category = Categories.Match(request.Category, categories)!,
        ExpiryDate = request.ExpiryDate!.Value,
        AddedOn = today,
        UserId = CurrentUserId(user)
    };
    db.FoodItems.Add(item);
    await db.SaveChangesAsync();
    return Results.Created($"/api/items/{item.Id}", FoodItemResponse.From(item, today));
});

// DELETE /api/items/{id}: remove one of the logged-in user's items (used up or thrown away).
items.MapDelete("/{id:int}", async (int id, FridgeDbContext db, ClaimsPrincipal user) =>
{
    var userId = CurrentUserId(user);
    // Another user's item gets the same 404 as a missing one, so nobody can probe other users' items.
    var item = await db.FoodItems.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId);
    if (item is null)
        return Results.NotFound();

    db.FoodItems.Remove(item);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Any other non-API address gets the UI's index.html.
app.MapFallbackToFile("index.html");

app.Run();
