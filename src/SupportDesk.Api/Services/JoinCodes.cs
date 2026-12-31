using System.Security.Cryptography;

namespace SupportDesk.Api.Services;

public static class JoinCodes
{
    // No 0/O or 1/I, so a code can be read out over the phone.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string Create() => RandomNumberGenerator.GetString(Alphabet, 10);
}
