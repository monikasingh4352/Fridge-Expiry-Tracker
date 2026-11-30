# CLAUDE.md

This file guides Claude Code when working in this repository.

## Project

**Fridge Expiry Tracker**: a small full-stack web app. The user adds food items with an expiry date and sees a list sorted so the item to use first is at the top. Items going off soon are shown in red.


## Tech stack

- **Front end:** React 18 + Vite 5, plain JavaScript (JSX), plain CSS. Folder: `ui/`
- **Back end:** .NET 10 minimal API (C#) with Entity Framework Core. Folder: `api/`
- **Database:** Azure SQL (database shared with other apps). Tables: `fridge.FoodItems`, `dbo.FridgeTracker_Users` (accounts: name, phone, email, password hash) and `dbo.FridgeTracker_Categories` (product categories). Tables are created by plain SQL scripts in `api/Database/`, which the API runs on startup (`DatabaseSetup.Run`). EF Core is only used to read and write data.

## How to run

**Easiest way:**
1. Double-click `start-local.bat` in the project folder.
2. Open http://localhost:5173 in the browser.
3. To stop, close the two windows that opened ("Fridge API" and "Fridge UI").

**Step by step (two terminals):**

| | Terminal 1: back end | Terminal 2: front end |
|---|---|---|
| Go to folder | `cd api` | `cd ui` |
| First time only | `az login` (needs read access to the Key Vault secret) | `npm install` |
| Start | `dotnet run` | `npm run dev` |
| Runs on | http://localhost:5080 | http://localhost:5173 (open this one) |

Start the back end first, then the front end.

**Check that it builds** (run after every change):
- `cd api` then `dotnet build`
- `cd ui` then `npm run build`

The front end forwards every `/api` call to the back end on port 5080 (set in `ui/vite.config.js`), so no CORS setup is needed locally.

## Structure

```
api/
  Program.cs            cookie login setup; endpoints: /api/auth/*, GET/POST /api/items, DELETE /api/items/{id}, GET /api/categories
  Models/FoodItem.cs    FoodItem and Category entities, request/response records, validation, Categories (lookup helper), ExpiryRules
  Models/User.cs        User entity, RegisterRequest/LoginRequest, UserRules validation, PasswordHashing (PBKDF2)
  Data/FridgeDbContext.cs  DbContext; maps the C# classes to the tables (names, schemas, lengths)
  Data/FridgeKeyVaultSecrets.cs  converts the Key Vault ODBC connection string for .NET
  Data/DatabaseSetup.cs runs the SQL scripts in Database/ on startup, in file name order
  Database/             SQL scripts: 01_create_tables.sql, 02_seed_categories.sql, 03_add_item_owner.sql
  FridgeApi.http        sample requests
ui/
  src/api.js            all fetch calls to the API
  src/App.jsx           checks who is logged in; shows LoginPage or FridgePage
  src/components/       LoginPage.jsx, FridgePage.jsx (items + summary counts), AddItemForm.jsx, ItemList.jsx
  src/App.css           styles (status colours)
start-local.bat         starts API + UI
```

## Business rules

- Status comes from days left until expiry, calculated in the **back end** (`ExpiryRules` in `api/Models/FoodItem.cs`):
  - `expired`: expiry date is in the past (dark red, name crossed out)
  - `soon`: 0 to 3 days left (`SoonThresholdDays = 3`) (red)
  - `fresh`: more than 3 days left (green)
- The API returns items sorted by expiry date (soonest first). The UI shows them in that order.
- Validation (back end): name required (max 100 chars), expiry date required, quantity 1–999, category required and must be in the list.
- Categories are stored in the table `dbo.FridgeTracker_Categories` (owned by the **back end**). The starting list (Dairy, Vegetables, Fruit, Meat & Fish, Bakery, Drinks, Leftovers, Other) is inserted by `api/Database/02_seed_categories.sql`. The API returns them in `Id` order from `GET /api/categories` and checks new items against the table. The UI loads them from the API; do not hard-code the list in the UI. To add a category, add a row to the table (or add it to `02_seed_categories.sql`).

## Login

- Sign-up asks for name (required, max 100), phone number (required; 7–15 digits, may contain +, spaces, dashes, brackets), email and password. Login asks only for email + password. Rules are in `UserRules` / `RegisterRequest` in `api/Models/User.cs`.
- Emails are stored trimmed and lower case; passwords are never stored, only a salted PBKDF2 hash (`PasswordHashing` in `api/Models/User.cs`). Password: 8–128 characters.
- After login the API sets an HttpOnly, SameSite=Strict cookie (`fridge.auth`, 8 hours, sliding). Built-in ASP.NET Core cookie authentication, no extra package.
- Endpoints: `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`.
- `/api/items` and `/api/categories` require login (`RequireAuthorization()`); they return 401 when logged out. Any new endpoint with fridge data must also require login.
- Wrong email and wrong password give the same message ("Email or password is wrong.") so nobody can find out which emails have accounts. Keep it that way.
- Each user only sees, adds and deletes their own items (`fridge.FoodItems.UserId`, set from the login cookie). Items added before owners existed have `UserId` NULL and are shown to nobody. Deleting another user's item returns 404, the same as a missing item.

## Database changes

- The connection string lives in Azure Key Vault: vault and secret name are in `api/appsettings.json` (`KeyVault:Uri`, `KeyVault:ConnectionStringSecret`, currently `FridgeEx`). At startup `api/Program.cs` reads only that one secret (latest version) with `DefaultAzureCredential`: `az login` locally (managed identity is skipped in Development), the app's managed identity when hosted in Azure.
- The secret is in ODBC format (`Driver=...;Uid=...;Pwd={...}`), shared with other tools. `FridgeKeyVaultSecrets.ToSqlClientConnectionString` (`api/Data/FridgeKeyVaultSecrets.cs`) drops `Driver` and converts it for .NET. Do not change the secret's format.
- The password is never in the project files. To bypass Key Vault (e.g. offline), set `KeyVault:Uri` to empty and give `ConnectionStrings:Fridge` via user-secrets or the env var `ConnectionStrings__Fridge`.
- The database is **shared with other apps**. Only ever touch the `fridge` schema (`FridgeDbContext.Schema`) and the two `dbo.FridgeTracker_*` tables. Never drop, rename or change any other table, especially in `dbo`.
- Tables are created with plain SQL scripts in `api/Database/`. On every start `DatabaseSetup.Run` (called from `api/Program.cs`) runs all `*.sql` files there in file name order. EF Core migrations are not used.
- Every script must be safe to run again and again: create only what is missing (`IF OBJECT_ID(...) IS NULL`, `IF NOT EXISTS`), never drop or recreate. Use one batch per file (no `GO`); wrap `CREATE SCHEMA` in `EXEC(...)`.
- To change a table or add one: add a new numbered script (e.g. `03_add_notes_column.sql`) instead of editing old ones, then update the model and `FridgeDbContext` to match.
- Scripts that drop or rename columns/tables delete data in the shared database. Tell the user and ask before writing one.
- `dbo.__EFMigrationsHistory` belongs to another app in the shared database. Never touch it.

## Rules for Claude

- Keep the three layers separate: business rules and validation in the **API**, display only in the **UI**. Do not duplicate the status calculation in the front end.
- All HTTP calls from the UI go through `ui/src/api.js`.
- Never hard-code secrets, API keys or connection strings with passwords. Use configuration (`appsettings.*.json` that is not committed, or environment variables).
- Never commit connection strings or passwords, `fridge.db`, `node_modules/`, `bin/`, `obj/` or `.env` files (see `.gitignore`).
- Don't add new libraries or frameworks (UI kits, state libraries, ORMs) without asking first. Keep the project small.
- Don't put ticket numbers or homework notes in code comments.
- Explain any plan in simple English before large changes, then make small, focused edits.
- After changes, run `dotnet build` and `npm run build` and confirm both succeed.
