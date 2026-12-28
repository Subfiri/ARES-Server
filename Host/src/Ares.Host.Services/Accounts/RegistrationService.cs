using System.Numerics;
using System.Text.Json.Nodes;
using Ares.Common.Logging;

namespace Ares.Host.Services.Accounts;

/// <summary>
/// Self-registration endpoint (<c>POST /ares/v1/register</c>). Clients send only an SRP-6a salt, verifier and
/// iteration count; the password is never transmitted to the Host.
/// </summary>
public sealed class RegistrationService(
    RegistrationMode mode,
    AccountDirectory accounts,
    RegistrationRateLimiter rateLimiter,
    JsonEventLog log)
{
    /// <summary>Path of the self-registration endpoint.</summary>
    public const string Path = "/ares/v1/register";

    /// <summary>Handles a self-registration request from <paramref name="clientAddress"/>.</summary>
    public ServiceReply Register(RegisterRequest request, string? clientAddress)
    {
        if (mode == RegistrationMode.Off)
        {
            return ServiceReply.Error(403, "registration_disabled");
        }

        if (!AccountDirectory.IsValidName(request.Name))
        {
            return ServiceReply.Error(400, "invalid_name");
        }

        byte[]? salt = Decode(request.Salt, Srp.SaltBytes);
        byte[]? verifier = Decode(request.Verifier, Srp.ModulusBytes);
        if (salt is null || verifier is null || !IsValidVerifier(verifier))
        {
            return ServiceReply.Error(400, "invalid_verifier");
        }

        if (request.Iterations != Srp.DefaultIterations)
        {
            return ServiceReply.Error(400, "invalid_iterations");
        }

        if (!rateLimiter.TryAcquire(clientAddress, out long retryAfterSeconds, out RegistrationRateLimiter.WaitReservation reservation))
        {
            log.Write("account_register", new JsonObject { ["mode"] = mode.ToWireValue(), ["result"] = "rate_limited" });
            return new ServiceReply(429, new RegistrationRateLimitedResponse("rate_limited", retryAfterSeconds));
        }

        string name = request.Name!;
        SrpVerifierRecord srp = new(Convert.ToBase64String(salt), Convert.ToBase64String(verifier), Srp.DefaultIterations);

        if (mode == RegistrationMode.Invite)
        {
            string? inviteHash = InviteDirectory.TryHashCode(request.Invite);
            if (inviteHash is null)
            {
                log.Write("account_register", new JsonObject { ["mode"] = mode.ToWireValue(), ["result"] = "invalid_invite" });
                return ServiceReply.Error(403, "invalid_invite");
            }

            AccountCreateResult inviteResult = accounts.CreateWithVerifierAndInvite(name, srp, inviteHash);
            return inviteResult switch
            {
                AccountCreateResult.Created => Created(name, reservation),
                AccountCreateResult.NameTaken => ServiceReply.Error(409, "name_taken"),
                AccountCreateResult.InvalidInvite => InvalidInvite(),
                _ => ServiceReply.Error(400, "invalid_name"),
            };
        }

        AccountCreateResult result = accounts.CreateWithVerifier(name, srp);
        if (result == AccountCreateResult.NameTaken)
        {
            return ServiceReply.Error(409, "name_taken");
        }

        if (result != AccountCreateResult.Created)
        {
            return ServiceReply.Error(400, "invalid_name");
        }

        log.Write("account_register", new JsonObject { ["name"] = name, ["mode"] = mode.ToWireValue(), ["result"] = "created" });
        return ServiceReply.Ok(new RegisterResponse(name));
    }

    private ServiceReply Created(string name, RegistrationRateLimiter.WaitReservation reservation)
    {
        rateLimiter.Release(reservation);
        log.Write("account_register", new JsonObject { ["name"] = name, ["mode"] = mode.ToWireValue(), ["result"] = "created" });
        return ServiceReply.Ok(new RegisterResponse(name));
    }

    private ServiceReply InvalidInvite()
    {
        log.Write("account_register", new JsonObject { ["mode"] = mode.ToWireValue(), ["result"] = "invalid_invite" });
        return ServiceReply.Error(403, "invalid_invite");
    }

    private static bool IsValidVerifier(byte[] verifier)
    {
        BigInteger value = Srp.Number(verifier);
        return value > 1 && value < Srp.N - 1;
    }

    private static byte[]? Decode(string? base64, int expectedBytes)
    {
        if (base64 is null || base64.Length > 1024)
        {
            return null;
        }

        try
        {
            byte[] decoded = Convert.FromBase64String(base64);
            return decoded.Length == expectedBytes ? decoded : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
