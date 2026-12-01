// Handles login for staff and customers, customer sign-up, and the no-password
// demo logins behind the "Try as" buttons. Returns a JWT.
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using SmartDesk.Api.Data;
using SmartDesk.Api.Models;
using SmartDesk.Api.Services;
using Microsoft.AspNetCore.RateLimiting;


namespace SmartDesk.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController: ControllerBase
{
    private readonly SmartDeskContext _context;
    private readonly IConfiguration _config;
    public AuthController (SmartDeskContext context, IConfiguration config)
    {
        _config = config;
        _context = context;
    }
    //POST/api/auth/login
    [HttpPost("login")]
    public async Task <IActionResult> Login ([FromBody] LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == email);

        // Demo accounts have no password — they are only reachable through POST /api/auth/demo.
        // The IsDemo check comes first, so their placeholder hash is never passed to bcrypt.
        if (user == null || user.IsDemo || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
                return Unauthorized(new { message = "Invalid email or password" });
        }

        return Ok(AuthResponse(user));
    }

    // POST /api/auth/demo   body: { "role": "customer" | "staff", "demoKey": "<from last time>" }
    // The "Try as customer / Try as staff" buttons. No password involved, so nothing
    // secret is in the frontend code or visible in the browser's dev tools.
    //  - customer: each browser gets its OWN demo customer, so it only sees its own complaints.
    //  - staff:    everyone shares the one demo staff account, which sees every ticket.
    // Every click is recorded in DemoSessions. Sending back the demoKey from the previous
    // response resumes the same session (and the same demo customer).
    // Rate limited per visitor so it can't be hammered.
    [EnableRateLimiting(RateLimits.DemoLogin)]
    [HttpPost("demo")]
    public async Task<IActionResult> Demo([FromBody] DemoRequest request)
    {
        var role = request.Role.Trim().ToLowerInvariant();
        if (role != Models.User.CustomerRole && role != Models.User.StaffRole)
        {
            return BadRequest(new { message = "Role must be customer or staff" });
        }

        // Returning visitor: same browser, same role → same session and demo user.
        var session = string.IsNullOrWhiteSpace(request.DemoKey) ? null
            : await _context.DemoSessions.FirstOrDefaultAsync(d => d.Key == request.DemoKey && d.Role == role);
        var user = session == null ? null
            : await _context.Users.FirstOrDefaultAsync(u => u.Id == session.UserId && u.IsDemo);

        if (session != null && user != null)
        {
            session.LastUsedAt = DateTime.UtcNow;
            session.Visits++;
            await _context.SaveChangesAsync();
            return Ok(AuthResponse(user, session.Key));
        }

        // New visitor.
        if (role == Models.User.StaffRole)
        {
            user = await _context.Users.FirstOrDefaultAsync(u => u.IsDemo && u.Role == Models.User.StaffRole);
            if (user == null) return NotFound(new { message = "Demo account is not available" });
        }
        else
        {
            // A fresh demo customer with no complaints yet. The name is left empty —
            // the visitor types their own name on the complaint form.
            user = new Models.User
            {
                Name = "",
                Email = $"demo-{Guid.NewGuid():N}@smartdesk.local",
                PasswordHash = SmartDeskContext.DemoNoPassword,
                Role = Models.User.CustomerRole,
                IsDemo = true,
            };
            _context.Users.Add(user);
            await _context.SaveChangesAsync();
        }

        session = new DemoSession
        {
            Key = Guid.NewGuid().ToString("N"),
            Role = role,
            UserId = user.Id,
        };
        _context.DemoSessions.Add(session);
        await _context.SaveChangesAsync();

        return Ok(AuthResponse(user, session.Key));
    }

    // POST /api/auth/register
    // Sign-up is only for customers. Staff accounts are created by the company, not the public.
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var email = request.Email.Trim().ToLowerInvariant();
        if (await _context.Users.AnyAsync(u => u.Email.ToLower() == email))
        {
            return Conflict(new { message = "An account with this email already exists" });
        }

        var user = new Models.User
        {
            Name = request.Name.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = Models.User.CustomerRole,
        };
        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        return Ok(AuthResponse(user));
    }

    // Login, register and demo return the same shape, so the frontend handles them the same way.
    // demoKey is only set for demo logins; the browser keeps it to resume its session.
    private object AuthResponse(User user, string? demoKey = null) => new
    {
        // HTTP is stateless — the server forgets the user after each request.
        // The token proves who the user is on every future request.
        token = GenerateToken(user),
        name = user.Name,
        // A demo customer's generated address is internal — don't show it in the UI.
        email = user.IsDemo && user.Role == Models.User.CustomerRole ? "" : user.Email,
        role = user.Role,
        isDemo = user.IsDemo,
        demoKey,
    };

    private string GenerateToken(User user)
    {
        // Uses the same secret key to sign AND verify the token.
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_config["Jwt:Key"]!)
        );

        // HMAC-SHA256 is the standard JWT signing algorithm.
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims =new[]
        {
            // NameIdentifier = user id. TicketsController uses it to know whose tickets these are.
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
        };
        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(
                double.Parse(_config["Jwt:ExpiryHours"]!)
            ),
            signingCredentials: credentials
        );
         return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

// Defines exactly what the login endpoint accepts.
public class LoginRequest
{
    [EmailAddress]
    public required string Email { get; set; }
    public required string Password { get; set; }
}

// Defines exactly what the demo endpoint accepts.
public class DemoRequest
{
    [Required]
    public required string Role { get; set; }

    // The key from this browser's previous demo login, if any.
    [StringLength(64)]
    public string? DemoKey { get; set; }
}

// Defines exactly what the sign-up endpoint accepts.
public class RegisterRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public required string Name { get; set; }

    [Required, EmailAddress]
    public required string Email { get; set; }

    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters")]
    public required string Password { get; set; }
}
