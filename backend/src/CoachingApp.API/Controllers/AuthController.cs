using Microsoft.AspNetCore.Mvc;
using CoachingApp.Core.DTOs;
using CoachingApp.Core.Interfaces;

namespace CoachingApp.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    [HttpPost("register/coach")]
    public async Task<IActionResult> RegisterCoach([FromBody] RegisterCoachRequest request)
    {
        try
        {
            var response = await _authService.RegisterCoachAsync(request);
            return Ok(response);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registering coach");
            return StatusCode(500, new { message = "An error occurred during registration" });
        }
    }

    [HttpPost("register/adherent")]
    public async Task<IActionResult> RegisterAdherent([FromBody] RegisterAdherentRequest request)
    {
        try
        {
            var response = await _authService.RegisterAdherentAsync(request);
            return Ok(response);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registering adherent");
            return StatusCode(500, new { message = "An error occurred during registration" });
        }
    }

    [HttpPost("send-verification-code")]
    public async Task<IActionResult> SendVerificationCode([FromBody] SendVerificationCodeRequest request)
    {
        try
        {
            var result = await _authService.SendVerificationCodeAsync(request.EmailOrPhone, request.UserType);
            if (result)
                return Ok(new { message = "Verification code sent successfully" });
            else
                return NotFound(new { message = "User not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending verification code");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    [HttpPost("verify")]
    public async Task<IActionResult> VerifyCode([FromBody] VerifyCodeRequest request)
    {
        try
        {
            var response = await _authService.VerifyAndLoginAsync(request);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error verifying code");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        try
        {
            var response = await _authService.LoginAsync(request);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during login");
            return StatusCode(500, new { message = "An error occurred during login" });
        }
    }

    // ───────────── Mot de passe oublié (coach) ─────────────

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        try
        {
            await _authService.RequestCoachPasswordResetAsync(request.Email);
        }
        catch (Exception ex)
        {
            // Même réponse en cas d'échec d'envoi : on ne révèle rien sur le compte.
            _logger.LogError(ex, "Error requesting password reset");
        }
        return Ok(new { message = "If an account exists for this address, a code has been sent." });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        try
        {
            await _authService.ResetCoachPasswordAsync(request);
            return Ok(new { message = "Your password has been changed. You can now sign in." });
        }
        catch (AuthFlowException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resetting password");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    // ───────────── Google ─────────────

    [HttpPost("google/login")]
    public async Task<IActionResult> GoogleLogin([FromBody] GoogleLoginRequest request)
    {
        try
        {
            return Ok(request.UserType == "Adherent"
                ? await _authService.GoogleLoginAdherentAsync(request.IdToken)
                : await _authService.GoogleLoginCoachAsync(request.IdToken));
        }
        catch (AuthFlowException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during Google login");
            return StatusCode(500, new { message = "An error occurred during login" });
        }
    }

    [HttpPost("google/register/coach")]
    public async Task<IActionResult> GoogleRegisterCoach([FromBody] GoogleRegisterCoachRequest request)
    {
        try
        {
            return Ok(await _authService.GoogleRegisterCoachAsync(request));
        }
        catch (AuthFlowException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during Google registration");
            return StatusCode(500, new { message = "An error occurred during registration" });
        }
    }

    [HttpPost("google/register/adherent")]
    public async Task<IActionResult> GoogleRegisterAdherent([FromBody] GoogleRegisterAdherentRequest request)
    {
        try
        {
            return Ok(await _authService.GoogleRegisterAdherentAsync(request));
        }
        catch (AuthFlowException ex)
        {
            return StatusCode(ex.StatusCode, new { code = ex.Code, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during Google adherent registration");
            return StatusCode(500, new { message = "An error occurred during registration" });
        }
    }

    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest request)
    {
        try
        {
            var response = await _authService.RefreshTokenAsync(request.RefreshToken);
            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error refreshing token");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }

    [HttpPost("revoke-token")]
    public async Task<IActionResult> RevokeToken([FromBody] RefreshTokenRequest request)
    {
        try
        {
            var result = await _authService.RevokeTokenAsync(request.RefreshToken);
            if (result)
                return Ok(new { message = "Token revoked successfully" });
            else
                return NotFound(new { message = "Token not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error revoking token");
            return StatusCode(500, new { message = "An error occurred" });
        }
    }
}
