using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace EduCatalog.Api.Controllers;

public record LoginRequest(string Email, string Password);

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly UserManager<User> _users;
    private readonly SignInManager<User> _signIn;
    private readonly IAntiforgery _antiforgery;

    public AuthController(
        UserManager<User> users,
        SignInManager<User> signIn,
        IAntiforgery antiforgery)
    {
        _users = users;
        _signIn = signIn;
        _antiforgery = antiforgery;
    }

    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult GetCsrfToken()
    {
        Response.Headers["Cache-Control"] = "no-store";

        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);

        return Ok(new { requestToken = tokens.RequestToken });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new
            {
                code = "INVALID_INPUT",
                message = "Вкажіть електронну пошту та пароль."
            });
        }

        var user = await _users.FindByEmailAsync(
            request.Email.Trim());

        if (user == null)
            return InvalidCredentials();

        var result = await _signIn.PasswordSignInAsync(
            user,
            request.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return StatusCode(429, new
            {
                code = "ACCOUNT_LOCKED",
                message = "Забагато спроб входу. Спробуйте пізніше."
            });
        }

        if (!result.Succeeded)
            return InvalidCredentials();

        return Ok(new
        {
            user.Id,
            user.Email,
            user.DisplayName,
            Roles = await _users.GetRolesAsync(user)
        });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await _users.GetUserAsync(User);

        if (user == null)
            return Unauthorized();

        return Ok(new
        {
            user.Id,
            user.Email,
            user.DisplayName,
            Roles = await _users.GetRolesAsync(user)
        });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return NoContent();
    }

    private IActionResult InvalidCredentials()
    {
        return Unauthorized(new
        {
            code = "INVALID_CREDENTIALS",
            message = "Неправильна електронна пошта або пароль."
        });
    }
}