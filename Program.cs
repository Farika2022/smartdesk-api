
 using SmartDesk.Api.Data;
 using Microsoft.EntityFrameworkCore;
 using Microsoft.AspNetCore.Authentication.JwtBearer;
 using Microsoft.IdentityModel.Tokens;
 using System.Net.Http.Headers;
 using System.Text;
 using SmartDesk.Api.Services;
 using System.Threading.RateLimiting;
 using Microsoft.AspNetCore.RateLimiting;
// WebApplication.CreateBuilder => sets up everything .NET needs to run:
// dependency injection, configuration, logging.
// builder = the setup phase. app = the running phase.
var builder = WebApplication.CreateBuilder(args);


//AddControllers =>  Tells .NET: I have controller classes. Find them and wire them up.
// Without this, TicketsController is never discovered.
builder.Services.AddControllers();


builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer=true,
                ValidateAudience=true,
                ValidateLifetime=true,
                ValidateIssuerSigningKey=true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidAudience= builder.Configuration["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)
                )
            };
    });

// AddDbContext => Registers SmartDeskContext with dependency injection.
// Every controller that needs the DB gets it automatically.

// AddDbContext => Tells Entity Framework: use PostgreSQL as the database provider.
// The connection string tells it where the database is.

// Read once at startup. Inside the lambda it would be looked up on every request, and
// if the settings file is re-read while briefly unreadable (e.g. iCloud syncing the
// folder), every later request would get an empty connection string and fail with 500.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not set.");
}
builder.Services.AddDbContext<SmartDeskContext>(options => options.UseNpgsql(connectionString));


// GROQ_API_KEY is read from the process environment ( a free key )
// If it's missing, the HttpClient is still built —
// requests just come back unauthorized, which TicketClassifierService catches and
// treats like any other classification failure.
var groqApiKey = Environment.GetEnvironmentVariable("GROQ_API_KEY");
builder.Services.AddHttpClient<ITicketClassifierService, TicketClassifierService>(client =>
{
    client.BaseAddress = new Uri("https://api.groq.com/openai/v1/");
    if (!string.IsNullOrEmpty(groqApiKey))
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", groqApiKey);
    }
});

// CORS => the browser blocks requests between different origins by default.
// CORS tells the browser: it is safe to allow the frontend to call this API.
// ALLOWED_ORIGINS is a comma-separated list (e.g. the deployed Vercel URL in
// production); it always includes the local Vite dev server so local dev keeps working.
var allowedOrigins = new[] { "http://localhost:5173" }
    .Concat((Environment.GetEnvironmentVariable("ALLOWED_ORIGINS") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .Distinct()
    .ToArray();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// Rate limits, per visitor IP. Anyone can get in through the "Try as" buttons, and every
// AI hint / submitted complaint uses the free Groq quota. These limits stop one visitor
// (or a bot) from using it all up so the AI keeps working for everyone else.
// Behind Railway/Render the real client IP is in X-Forwarded-For.
static string ClientIp(HttpContext http) =>
    http.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
    ?? http.Connection.RemoteIpAddress?.ToString()
    ?? "unknown";

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // AI calls: live hints + classification on submit. Far more than a person needs while typing.
    options.AddPolicy(RateLimits.Ai, http => RateLimitPartition.GetFixedWindowLimiter(
        ClientIp(http), _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    // "Try as customer / staff" logins.
    options.AddPolicy(RateLimits.DemoLogin, http => RateLimitPartition.GetFixedWindowLimiter(
        ClientIp(http), _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

//  UseCors before MapControllers => Middleware runs in order. CORS must be checked before
// the request reaches the controller. Order matters in .NET.
app.UseCors("AllowReact");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
// MapControllers => Connects the URL routes to the controller methods.
// GET /api/tickets → TicketsController.GetAll()
// Without this, the endpoints never get registered.
app.MapControllers();
// Railway does not have a terminal to run dotnet ef manually.
// This applies any pending migrations automatically when the app starts.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SmartDeskContext>();
    db.Database.Migrate();
}
app.Run();
