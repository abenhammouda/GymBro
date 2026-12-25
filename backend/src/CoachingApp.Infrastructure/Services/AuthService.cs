using System.Security.Cryptography;
using System.Text;
using BCrypt.Net;
using CoachingApp.Core.DTOs;
using CoachingApp.Core.Entities;
using CoachingApp.Core.Interfaces;
using CoachingApp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CoachingApp.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly ICoachRepository _coachRepository;
    private readonly IAdherentRepository _adherentRepository;
    private readonly CoachingDbContext _context;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly ISmsService _smsService;
    private readonly IGoogleTokenValidator _google;
    private readonly ILogger<AuthService> _logger;

    // Mot de passe oublié
    public const int ResetCodeMinutes = 10;
    public const int ResetMaxAttempts = 5;
    public const int ResetResendSeconds = 60;
    public const int MinPasswordLength = 8;

    public AuthService(
        ICoachRepository coachRepository,
        IAdherentRepository adherentRepository,
        CoachingDbContext context,
        ITokenService tokenService,
        IEmailService emailService,
        ISmsService smsService,
        IGoogleTokenValidator google,
        ILogger<AuthService> logger)
    {
        _coachRepository = coachRepository;
        _adherentRepository = adherentRepository;
        _context = context;
        _tokenService = tokenService;
        _emailService = emailService;
        _smsService = smsService;
        _google = google;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterCoachAsync(RegisterCoachRequest request)
    {
        // Validate that at least email or phone is provided
        if (string.IsNullOrEmpty(request.Email) && string.IsNullOrEmpty(request.PhoneNumber))
            throw new ArgumentException("Email or phone number is required");

        // Check if coach already exists
        if (!string.IsNullOrEmpty(request.Email))
        {
            var existingByEmail = await _coachRepository.GetByEmailAsync(request.Email);
            if (existingByEmail != null)
                throw new InvalidOperationException("A coach with this email already exists");
        }

        if (!string.IsNullOrEmpty(request.PhoneNumber))
        {
            var existingByPhone = await _coachRepository.GetByPhoneAsync(request.PhoneNumber);
            if (existingByPhone != null)
                throw new InvalidOperationException("A coach with this phone number already exists");
        }

        // Create coach
        var coach = new Coach
        {
            Name = request.Name,
            Email = request.Email ?? string.Empty,
            PhoneNumber = request.PhoneNumber,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, 12),
            Bio = request.Bio,
            Specialization = request.Specialization,
            VerificationCode = GenerateVerificationCode(),
            VerificationCodeExpiry = DateTime.UtcNow.AddMinutes(10)
        };

        await _coachRepository.AddAsync(coach);

        // Send verification code
        await SendVerificationCodeInternalAsync(coach);

        throw new InvalidOperationException("Please verify your account with the code sent to your email/phone");
    }

    public async Task<AuthResponse> RegisterAdherentAsync(RegisterAdherentRequest request)
    {
        // Check if adherent already exists
        var existing = await _adherentRepository.GetByEmailAsync(request.Email);
        if (existing != null)
            throw new InvalidOperationException("An adherent with this email already exists");

        // Create adherent
        var adherent = new Adherent
        {
            Name = request.Name,
            Email = request.Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, 12),
            DateOfBirth = request.DateOfBirth,
            Gender = request.Gender,
            Height = request.Height,
            VerificationCode = GenerateVerificationCode(),
            VerificationCodeExpiry = DateTime.UtcNow.AddMinutes(10)
        };

        await _adherentRepository.AddAsync(adherent);

        // Send verification code
        await _emailService.SendVerificationEmailAsync(adherent.Email, adherent.VerificationCode!, adherent.Name);

        throw new InvalidOperationException("Please verify your account with the code sent to your email");
    }

    public async Task<bool> SendVerificationCodeAsync(string emailOrPhone, string userType)
    {
        if (userType == "Coach")
        {
            var coach = await _coachRepository.GetByEmailOrPhoneAsync(emailOrPhone);
            if (coach == null) return false;

            coach.VerificationCode = GenerateVerificationCode();
            coach.VerificationCodeExpiry = DateTime.UtcNow.AddMinutes(10);
            await _coachRepository.UpdateAsync(coach);

            await SendVerificationCodeInternalAsync(coach);
            return true;
        }
        else
        {
            var adherent = await _adherentRepository.GetByEmailAsync(emailOrPhone);
            if (adherent == null) return false;

            adherent.VerificationCode = GenerateVerificationCode();
            adherent.VerificationCodeExpiry = DateTime.UtcNow.AddMinutes(10);
            await _adherentRepository.UpdateAsync(adherent);

            await _emailService.SendVerificationEmailAsync(adherent.Email, adherent.VerificationCode!, adherent.Name);
            return true;
        }
    }

    public async Task<AuthResponse> VerifyAndLoginAsync(VerifyCodeRequest request)
    {
        if (request.UserType == "Coach")
        {
            var coach = await _coachRepository.GetByEmailOrPhoneAsync(request.EmailOrPhone);
            if (coach == null || coach.VerificationCode != request.VerificationCode)
                throw new UnauthorizedAccessException("Invalid verification code");

            if (coach.VerificationCodeExpiry < DateTime.UtcNow)
                throw new UnauthorizedAccessException("Verification code has expired");

            // Mark as verified
            if (!string.IsNullOrEmpty(coach.Email) && coach.Email == request.EmailOrPhone)
                coach.IsEmailVerified = true;
            if (!string.IsNullOrEmpty(coach.PhoneNumber) && coach.PhoneNumber == request.EmailOrPhone)
                coach.IsPhoneVerified = true;

            coach.VerificationCode = null;
            coach.VerificationCodeExpiry = null;
            await _coachRepository.UpdateAsync(coach);

            // Generate tokens
            return await GenerateAuthResponseAsync(coach.CoachId, "Coach", coach.Email);
        }
        else
        {
            var adherent = await _adherentRepository.GetByEmailAsync(request.EmailOrPhone);
            if (adherent == null || adherent.VerificationCode != request.VerificationCode)
                throw new UnauthorizedAccessException("Invalid verification code");

            if (adherent.VerificationCodeExpiry < DateTime.UtcNow)
                throw new UnauthorizedAccessException("Verification code has expired");

            adherent.IsEmailVerified = true;
            adherent.VerificationCode = null;
            adherent.VerificationCodeExpiry = null;
            await _adherentRepository.UpdateAsync(adherent);

            return await GenerateAuthResponseAsync(adherent.AdherentId, "Adherent", adherent.Email);
        }
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        if (request.UserType == "Coach")
        {
            var coach = await _coachRepository.GetByEmailOrPhoneAsync(request.EmailOrPhone);
            if (coach == null || string.IsNullOrEmpty(coach.PasswordHash) || !BCrypt.Net.BCrypt.Verify(request.Password, coach.PasswordHash))
                throw new UnauthorizedAccessException("Invalid credentials");

            // Check if email/phone is verified
            bool isVerified = false;
            if (!string.IsNullOrEmpty(coach.Email) && coach.Email == request.EmailOrPhone)
                isVerified = coach.IsEmailVerified;
            else if (!string.IsNullOrEmpty(coach.PhoneNumber) && coach.PhoneNumber == request.EmailOrPhone)
                isVerified = coach.IsPhoneVerified;

            if (!isVerified)
                throw new UnauthorizedAccessException("Please verify your account before logging in. Check your email/phone for the verification code.");

            return await GenerateAuthResponseAsync(coach.CoachId, "Coach", coach.Email);
        }
        else
        {
            var adherent = await _adherentRepository.GetByEmailAsync(request.EmailOrPhone);
            if (adherent == null || string.IsNullOrEmpty(adherent.PasswordHash) || !BCrypt.Net.BCrypt.Verify(request.Password, adherent.PasswordHash))
                throw new UnauthorizedAccessException("Invalid credentials");

            // Check if email is verified
            if (!adherent.IsEmailVerified)
                throw new UnauthorizedAccessException("Please verify your account before logging in. Check your email for the verification code.");

            return await GenerateAuthResponseAsync(adherent.AdherentId, "Adherent", adherent.Email);
        }
    }

    public async Task<AuthResponse> RefreshTokenAsync(string refreshToken)
    {
        var token = await _context.RefreshTokens
            .FirstOrDefaultAsync(t => t.Token == refreshToken && !t.IsRevoked && t.ExpiryDate > DateTime.UtcNow);

        if (token == null)
            throw new UnauthorizedAccessException("Invalid or expired refresh token");

        return await GenerateAuthResponseAsync(token.UserId, token.UserType.ToString(), "");
    }

    public async Task<bool> RevokeTokenAsync(string refreshToken)
    {
        var token = await _context.RefreshTokens.FirstOrDefaultAsync(t => t.Token == refreshToken);
        if (token == null) return false;

        token.IsRevoked = true;
        token.RevokedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return true;
    }

    // ───────────── Mot de passe oublié (coach) ─────────────

    public async Task RequestCoachPasswordResetAsync(string email)
    {
        email = (email ?? string.Empty).Trim();
        if (email.Length == 0) return;

        var coach = await _coachRepository.GetByEmailAsync(email);
        if (coach == null || !coach.IsActive)
        {
            _logger.LogInformation("Password reset requested for an unknown or inactive coach address");
            return; // même réponse côté API : on ne révèle pas si le compte existe
        }

        var now = DateTime.UtcNow;
        if (coach.PasswordResetRequestedAt > now.AddSeconds(-ResetResendSeconds))
            return; // un code vient d'être envoyé : pas de renvoi en rafale

        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        coach.PasswordResetCodeHash = HashResetCode(coach.CoachId, code);
        coach.PasswordResetExpiry = now.AddMinutes(ResetCodeMinutes);
        coach.PasswordResetAttempts = 0;
        coach.PasswordResetRequestedAt = now;
        await _coachRepository.UpdateAsync(coach);

        await _emailService.SendPasswordResetEmailAsync(coach.Email, code, coach.Name);
    }

    public async Task ResetCoachPasswordAsync(ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < MinPasswordLength)
            throw new AuthFlowException("weak_password", 400, $"Password must be at least {MinPasswordLength} characters");

        var coach = await _coachRepository.GetByEmailAsync((request.Email ?? string.Empty).Trim());
        if (coach == null || coach.PasswordResetCodeHash == null || coach.PasswordResetExpiry == null)
            throw new AuthFlowException("invalid_code", 400, "Invalid or expired code");

        if (coach.PasswordResetExpiry < DateTime.UtcNow)
        {
            ClearResetCode(coach);
            await _coachRepository.UpdateAsync(coach);
            throw new AuthFlowException("code_expired", 400, "This code has expired. Request a new one.");
        }

        if (coach.PasswordResetAttempts >= ResetMaxAttempts)
        {
            ClearResetCode(coach);
            await _coachRepository.UpdateAsync(coach);
            throw new AuthFlowException("too_many_attempts", 400, "Too many attempts. Request a new code.");
        }

        var expected = Convert.FromHexString(coach.PasswordResetCodeHash);
        var given = Convert.FromHexString(HashResetCode(coach.CoachId, (request.Code ?? string.Empty).Trim()));
        if (!CryptographicOperations.FixedTimeEquals(expected, given))
        {
            coach.PasswordResetAttempts++;
            if (coach.PasswordResetAttempts >= ResetMaxAttempts) ClearResetCode(coach);
            await _coachRepository.UpdateAsync(coach);
            throw new AuthFlowException("invalid_code", 400, "Invalid or expired code");
        }

        coach.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword, 12);
        coach.IsEmailVerified = true; // le code reçu par e-mail prouve l'adresse
        ClearResetCode(coach);

        // Ferme toutes les sessions ouvertes : un voleur de session perd l'accès.
        var tokens = await _context.RefreshTokens
            .Where(t => t.UserId == coach.CoachId && t.UserType == Core.Enums.SenderType.Coach && !t.IsRevoked)
            .ToListAsync();
        foreach (var t in tokens)
        {
            t.IsRevoked = true;
            t.RevokedAt = DateTime.UtcNow;
        }
        await _coachRepository.UpdateAsync(coach);
    }

    private static void ClearResetCode(Coach coach)
    {
        coach.PasswordResetCodeHash = null;
        coach.PasswordResetExpiry = null;
        coach.PasswordResetAttempts = 0;
    }

    private static string HashResetCode(int coachId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"coach-reset:{coachId}:{code}")));

    // ───────────── Google (coach) ─────────────

    public async Task<AuthResponse> GoogleLoginCoachAsync(string idToken)
    {
        var identity = await ValidateGoogleAsync(idToken);

        var coach = await FindCoachForGoogleAsync(identity)
            ?? throw new AuthFlowException("no_account", 404, "No CoachFlow account uses this Google address");

        if (!coach.IsActive)
            throw new AuthFlowException("account_disabled", 403, "This account is disabled");

        if (coach.GoogleSubject == null)
            coach.GoogleSubject = identity.Subject; // premier passage par Google : rattachement
        else if (coach.GoogleSubject != identity.Subject)
            throw new AuthFlowException("google_mismatch", 401, "This account is linked to another Google account");

        // Adresse jamais confirmée : le mot de passe a pu être choisi par quelqu'un d'autre, avant le vrai propriétaire.
        if (!coach.IsEmailVerified) coach.PasswordHash = string.Empty;
        coach.IsEmailVerified = true;
        await _coachRepository.UpdateAsync(coach);

        return await GenerateAuthResponseAsync(coach.CoachId, "Coach", coach.Email);
    }

    public async Task<AuthResponse> GoogleRegisterCoachAsync(GoogleRegisterCoachRequest request)
    {
        var identity = await ValidateGoogleAsync(request.IdToken);

        if (await FindCoachForGoogleAsync(identity) != null)
            throw new AuthFlowException("account_exists", 409, "You already have an account. Sign in instead.");

        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        if (phone != null && await _coachRepository.GetByPhoneAsync(phone) != null)
            throw new AuthFlowException("phone_exists", 409, "A coach with this phone number already exists");

        var name = string.IsNullOrWhiteSpace(request.Name) ? identity.Name : request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new AuthFlowException("name_required", 400, "Name is required");

        var coach = new Coach
        {
            Name = name,
            Email = identity.Email,
            PhoneNumber = phone,
            PasswordHash = string.Empty, // pas de mot de passe : connexion Google, ou « mot de passe oublié » pour en définir un
            Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim(),
            Specialization = string.IsNullOrWhiteSpace(request.Specialization) ? null : request.Specialization.Trim(),
            GoogleSubject = identity.Subject,
            IsEmailVerified = true // vérifiée par Google
        };
        await _coachRepository.AddAsync(coach);

        var response = await GenerateAuthResponseAsync(coach.CoachId, "Coach", coach.Email);

        // Le compte existe déjà : un e-mail en échec ne doit pas faire échouer l'inscription.
        try
        {
            await _emailService.SendGoogleWelcomeEmailAsync(identity.Email, coach.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Google welcome email failed for coach {CoachId}", coach.CoachId);
        }

        return response;
    }

    // ───────────── Google (adhérent) : mêmes règles que pour le coach ─────────────

    public async Task<AuthResponse> GoogleLoginAdherentAsync(string idToken)
    {
        var identity = await ValidateGoogleAsync(idToken);

        var adherent = await FindAdherentForGoogleAsync(identity)
            ?? throw new AuthFlowException("no_account", 404, "No CoachFlow account uses this Google address");

        if (!adherent.IsActive)
            throw new AuthFlowException("account_disabled", 403, "This account is disabled");
        if (adherent.GoogleSubject != null && adherent.GoogleSubject != identity.Subject)
            throw new AuthFlowException("google_mismatch", 401, "This account is linked to another Google account");

        adherent.GoogleSubject = identity.Subject;
        if (!adherent.IsEmailVerified) adherent.PasswordHash = string.Empty; // même raison que pour le coach
        adherent.IsEmailVerified = true;
        await _adherentRepository.UpdateAsync(adherent);

        return await GenerateAuthResponseAsync(adherent.AdherentId, "Adherent", adherent.Email);
    }

    public async Task<AuthResponse> GoogleRegisterAdherentAsync(GoogleRegisterAdherentRequest request)
    {
        var identity = await ValidateGoogleAsync(request.IdToken);

        if (await FindAdherentForGoogleAsync(identity) != null)
            throw new AuthFlowException("account_exists", 409, "You already have an account. Sign in instead.");

        var name = !string.IsNullOrWhiteSpace(request.Name) ? request.Name.Trim()
            : !string.IsNullOrWhiteSpace(identity.Name) ? identity.Name : identity.Email.Split('@')[0];
        var adherent = new Adherent
        {
            Name = name,
            Email = identity.Email,
            PasswordHash = string.Empty,
            GoogleSubject = identity.Subject,
            IsEmailVerified = true
        };
        await _adherentRepository.AddAsync(adherent);
        var response = await GenerateAuthResponseAsync(adherent.AdherentId, "Adherent", adherent.Email);

        // Le compte existe déjà : un e-mail en échec ne doit pas faire échouer l'inscription.
        try
        {
            await _emailService.SendWelcomeEmailAsync(adherent.Email, adherent.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Welcome email failed for adherent {AdherentId}", adherent.AdherentId);
        }

        return response;
    }

    private async Task<Adherent?> FindAdherentForGoogleAsync(GoogleIdentity identity) =>
        await _adherentRepository.FirstOrDefaultAsync(a => a.GoogleSubject == identity.Subject)
        ?? await _adherentRepository.GetByEmailAsync(identity.Email);

    private async Task<GoogleIdentity> ValidateGoogleAsync(string idToken)
    {
        if (!_google.IsConfigured)
            throw new AuthFlowException("google_not_configured", 503, "Google sign-in is not available");

        var identity = string.IsNullOrWhiteSpace(idToken) ? null : await _google.ValidateAsync(idToken);
        if (identity == null)
            throw new AuthFlowException("invalid_google_token", 401, "Google sign-in failed. Please try again.");

        // Sans adresse vérifiée par Google, on ne rattache ni ne crée rien (sinon prise de compte possible).
        if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
            throw new AuthFlowException("email_not_verified", 401, "Your Google address is not verified");

        return identity;
    }

    private async Task<Coach?> FindCoachForGoogleAsync(GoogleIdentity identity) =>
        await _coachRepository.FirstOrDefaultAsync(c => c.GoogleSubject == identity.Subject)
        ?? await _coachRepository.GetByEmailAsync(identity.Email);

    private async Task<AuthResponse> GenerateAuthResponseAsync(int userId, string userType, string email)
    {
        var accessToken = _tokenService.GenerateAccessToken(userId, userType, email);
        var refreshToken = _tokenService.GenerateRefreshToken();

        // Save refresh token
        var refreshTokenEntity = new RefreshToken
        {
            UserId = userId,
            UserType = userType == "Coach" ? Core.Enums.SenderType.Coach : Core.Enums.SenderType.Adherent,
            Token = refreshToken,
            ExpiryDate = DateTime.UtcNow.AddDays(7)
        };

        await _context.RefreshTokens.AddAsync(refreshTokenEntity);
        await _context.SaveChangesAsync();

        // Get user object
        object user;
        if (userType == "Coach")
            user = await _coachRepository.GetByIdAsync(userId) ?? new object();
        else
            user = await _adherentRepository.GetByIdAsync(userId) ?? new object();

        return new AuthResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = 3600, // 1 hour
            User = user,
            UserType = userType
        };
    }

    private string GenerateVerificationCode()
    {
        return new Random().Next(100000, 999999).ToString();
    }

    private async Task SendVerificationCodeInternalAsync(Coach coach)
    {
        if (!string.IsNullOrEmpty(coach.Email))
        {
            await _emailService.SendVerificationEmailAsync(coach.Email, coach.VerificationCode!, coach.Name);
        }
        else if (!string.IsNullOrEmpty(coach.PhoneNumber))
        {
            await _smsService.SendVerificationSmsAsync(coach.PhoneNumber, coach.VerificationCode!);
        }
    }
}
