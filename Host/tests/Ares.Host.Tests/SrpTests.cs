using System.Numerics;
using System.Security.Cryptography;
using Ares.Host.Services.Accounts;

namespace Ares.Host.Tests;

public sealed class SrpTests
{
    private const int FastIterations = 1_000;

    [Fact]
    public void Valid_client_proof_verifies_and_returns_expected_server_proof()
    {
        const string NameKey = "alice";
        const string Password = "correct-horse-battery-staple";
        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] verifier = Srp.Verifier(Password, salt, FastIterations);
        (BigInteger b, byte[] serverPublic) = Srp.ServerChallenge(verifier);

        // Client side
        BigInteger a = Srp.Number(RandomNumberGenerator.GetBytes(32));
        byte[] clientPublic = Srp.Pad(BigInteger.ModPow(Srp.G, a, Srp.N));
        BigInteger u = Srp.Number(Srp.Hash(clientPublic, serverPublic));
        BigInteger x = Srp.PrivateKey(Password, salt, FastIterations);
        BigInteger v = BigInteger.ModPow(Srp.G, x, Srp.N);
        BigInteger sharedBase = (Srp.Number(serverPublic) - ((Srp.K * v) % Srp.N) + Srp.N) % Srp.N;
        BigInteger clientShared = BigInteger.ModPow(sharedBase, a + (u * x), Srp.N);
        byte[] key = Srp.Hash(Srp.Pad(clientShared));
        byte[] clientProof = Srp.ClientProof(NameKey, salt, clientPublic, serverPublic, key);

        byte[]? serverProof = Srp.VerifyClient(NameKey, salt, verifier, clientPublic, b, serverPublic, clientProof);

        Assert.NotNull(serverProof);
        Assert.Equal(Srp.Hash(clientPublic, clientProof, key), serverProof);
    }

    [Fact]
    public void Wrong_password_or_account_name_is_rejected()
    {
        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] verifier = Srp.Verifier("right-password", salt, FastIterations);
        (BigInteger b, byte[] serverPublic) = Srp.ServerChallenge(verifier);
        (byte[] clientPublic, byte[] wrongPasswordProof) = ComputeClientProof("alice", "wrong-password", salt, serverPublic);
        Assert.Null(Srp.VerifyClient("alice", salt, verifier, clientPublic, b, serverPublic, wrongPasswordProof));

        (byte[] rightPublic, byte[] rightProof) = ComputeClientProof("alice", "right-password", salt, serverPublic);
        Assert.Null(Srp.VerifyClient("bob", salt, verifier, rightPublic, b, serverPublic, rightProof));
    }

    [Fact]
    public void Invalid_client_public_value_is_rejected()
    {
        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        byte[] verifier = Srp.Verifier("pw", salt, FastIterations);
        (BigInteger b, byte[] serverPublic) = Srp.ServerChallenge(verifier);
        byte[] dummyProof = new byte[32];

        Assert.Null(Srp.VerifyClient("alice", salt, verifier, new byte[Srp.ModulusBytes - 1], b, serverPublic, dummyProof));
        Assert.Null(Srp.VerifyClient("alice", salt, verifier, Srp.Pad(BigInteger.Zero), b, serverPublic, dummyProof));
        Assert.Null(Srp.VerifyClient("alice", salt, verifier, Srp.Pad(Srp.N), b, serverPublic, dummyProof));
    }

    [Fact]
    public void Pad_and_Number_round_trip_big_endian_unsigned_values()
    {
        BigInteger value = new(0x0102_0304_0506_0708UL);
        byte[] padded = Srp.Pad(value);

        Assert.Equal(Srp.ModulusBytes, padded.Length);
        Assert.Equal(0, padded[0]);
        Assert.Equal(value, Srp.Number(padded));
    }

    private static (byte[] ClientPublic, byte[] Proof) ComputeClientProof(string nameKey, string password, byte[] salt, byte[] serverPublic)
    {
        BigInteger a = Srp.Number(RandomNumberGenerator.GetBytes(32));
        byte[] clientPublic = Srp.Pad(BigInteger.ModPow(Srp.G, a, Srp.N));
        BigInteger u = Srp.Number(Srp.Hash(clientPublic, serverPublic));
        BigInteger x = Srp.PrivateKey(password, salt, FastIterations);
        BigInteger v = BigInteger.ModPow(Srp.G, x, Srp.N);
        BigInteger sharedBase = (Srp.Number(serverPublic) - ((Srp.K * v) % Srp.N) + Srp.N) % Srp.N;
        BigInteger clientShared = BigInteger.ModPow(sharedBase, a + (u * x), Srp.N);
        byte[] key = Srp.Hash(Srp.Pad(clientShared));
        return (clientPublic, Srp.ClientProof(nameKey, salt, clientPublic, serverPublic, key));
    }
}
