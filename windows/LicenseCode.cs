// The form of the computer codes and the access codes, shared by Draftline and the program that makes the codes.
// An access code is signed with the owner's private key, which is never part of the app or of this repository.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

static class LicenseCode
{
    const string Abc = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";   // no I, L, O or U: they look like other letters
    const string Head = "DL1";
    static readonly DateTime Day0 = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    static string Text(byte[] b)
    {
        var s = new StringBuilder(); int acc = 0, bits = 0;
        foreach (var x in b) { acc = (acc << 8) | x; bits += 8; while (bits >= 5) { bits -= 5; s.Append(Abc[(acc >> bits) & 31]); } acc &= (1 << bits) - 1; }
        if (bits > 0) s.Append(Abc[(acc << (5 - bits)) & 31]);
        return s.ToString();
    }
    static byte[] Bytes(string t)
    {
        var o = new MemoryStream(); int acc = 0, bits = 0;
        foreach (var c in t) { int v = Abc.IndexOf(c); if (v < 0) return null; acc = (acc << 5) | v; bits += 5; if (bits >= 8) { bits -= 8; o.WriteByte((byte)(acc >> bits)); acc &= (1 << bits) - 1; } }
        return o.ToArray();
    }
    // Capital letters, without spaces, dashes and line ends; letters that look like numbers are read as numbers.
    static string Clean(string s)
    {
        var b = new StringBuilder();
        foreach (var c in (s ?? "").ToUpperInvariant()) if (c == 'O') b.Append('0'); else if (c == 'I' || (c == 'L')) b.Append('1'); else if (Abc.IndexOf(c) >= 0) b.Append(c); else if (!char.IsWhiteSpace(c) && !char.IsControl(c) && c != '-' && c != '​') b.Append('?');
        return b.ToString();
    }
    static byte[] Hash(string s) { using (var h = SHA256.Create()) return h.ComputeHash(Encoding.UTF8.GetBytes(s)); }
    static string CheckLetters(string eight) { return Text(Hash("DRAFTLINE-CHECK|" + eight)).Substring(0, 2); }

    // The computer code: 8 letters from the computer, and 2 that find typing mistakes. For example AB12C-D34EF.
    public static string ComputerCode(string machineId)
    {
        var a = Text(Hash("DRAFTLINE-PC|" + machineId)).Substring(0, 8); a += CheckLetters(a);
        return a.Substring(0, 5) + "-" + a.Substring(5);
    }
    // The same code written the usual way, or null if it was typed or copied wrongly.
    public static string ReadComputerCode(string s)
    {
        var a = Clean(s);
        return a.Length == 10 && a.IndexOf('?') < 0 && CheckLetters(a.Substring(0, 8)) == a.Substring(8) ? a.Substring(0, 5) + "-" + a.Substring(5) : null;
    }

    static int DayOf(DateTime utc) { return (int)Math.Floor((utc - Day0).TotalDays); }
    static byte[] Message(string computer, byte[] days) { return Encoding.UTF8.GetBytes("DRAFTLINE-CODE-1|" + computer + "|" + BitConverter.ToString(days)); }

    // end: the first moment the code no longer works; null for a code without an end.
    public static string Make(CngKey key, string computer, DateTime nowUtc, DateTime? endUtc)
    {
        computer = ReadComputerCode(computer); if (computer == null) throw new ArgumentException("The computer code is not complete or has a typing mistake.");
        int from = DayOf(nowUtc), to = endUtc == null ? 0 : (int)Math.Ceiling((endUtc.Value - Day0).TotalDays);
        if (from < 0 || from > 65535 || to < 0 || to > 65535 || (endUtc != null && to <= from)) throw new ArgumentException("The dates are not right.");
        var days = new[] { (byte)(from >> 8), (byte)from, (byte)(to >> 8), (byte)to };
        byte[] sig; using (var ec = new ECDsaCng(key)) { ec.HashAlgorithm = CngAlgorithm.Sha256; sig = ec.SignData(Message(computer, days)); }
        var all = new byte[4 + sig.Length]; days.CopyTo(all, 0); sig.CopyTo(all, 4);
        var t = Text(all); var b = new StringBuilder(Head);
        for (int i = 0; i < t.Length; i += 6) b.Append('-').Append(t, i, Math.Min(6, t.Length - i));
        return b.ToString();
    }

    public enum Result { Good, Wrong, Ended }

    public static Result Check(string code, string computer, string publicKey, DateTime nowUtc, out DateTime endUtc)
    {
        endUtc = DateTime.MinValue;
        try
        {
            // "DL1" is cleaned to "D11"
            var t = Clean(code); if (!t.StartsWith("D11") || t.Length != 3 + 109) return Result.Wrong;
            var all = Bytes(t.Substring(3)); if (all == null || all.Length != 68) return Result.Wrong;
            var days = new byte[4]; var sig = new byte[64]; Array.Copy(all, days, 4); Array.Copy(all, 4, sig, 0, 64);
            using (var k = CngKey.Import(Convert.FromBase64String(publicKey), CngKeyBlobFormat.EccPublicBlob))
            using (var ec = new ECDsaCng(k)) { ec.HashAlgorithm = CngAlgorithm.Sha256; if (!ec.VerifyData(Message(computer, days), sig)) return Result.Wrong; }
            int from = days[0] << 8 | days[1], to = days[2] << 8 | days[3];
            if (DayOf(nowUtc) < from - 1) return Result.Wrong;   // the clock of the computer is behind
            endUtc = to == 0 ? DateTime.MaxValue : Day0.AddDays(to);
            return nowUtc < endUtc ? Result.Good : Result.Ended;
        }
        catch (CryptographicException) { return Result.Wrong; }
        catch (FormatException) { return Result.Wrong; }
    }
}
