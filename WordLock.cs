// Punctual - Copyright (C) 2026 Able-Ware. GPL-3.0-or-later; see LICENSE.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Punctual
{
    /// <summary>
    /// The password that hides My words. Only a salted hash of it is kept, so it can be checked but not read back. While there's a
    /// password, the words are stored encrypted by Windows for this user account rather than as plain text. Punctual itself can
    /// still read them, as it needs them to do its work, so this keeps out people who look, not other programs running as this user.
    /// </summary>
    public static class WordLock
    {
        const int Rounds = 210000;

        public static string Make(string password)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            return Rounds + "." + Convert.ToBase64String(salt) + "." + Convert.ToBase64String(Hash(password, salt, Rounds));
        }

        public static bool Fits(string password, string kept)
        {
            try
            {
                var p = kept.Split('.');
                return CryptographicOperations.FixedTimeEquals(Hash(password, Convert.FromBase64String(p[1]), int.Parse(p[0])), Convert.FromBase64String(p[2]));
            }
            catch { return false; }
        }

        static byte[] Hash(string password, byte[] salt, int rounds) => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password ?? ""), salt, rounds, HashAlgorithmName.SHA256, 32);

        public static string Seal(IEnumerable<string> words) => Convert.ToBase64String(ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(words.ToList()), null, DataProtectionScope.CurrentUser));

        /// <summary>The words again, or null if this isn't the Windows account that stored them.</summary>
        public static List<string> Open(string sealedWords)
        {
            try { return JsonSerializer.Deserialize<List<string>>(ProtectedData.Unprotect(Convert.FromBase64String(sealedWords), null, DataProtectionScope.CurrentUser)); }
            catch { return null; }
        }
    }
}
