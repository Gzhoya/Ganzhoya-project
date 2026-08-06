using System;
using System.Security.Cryptography;
using System.Text;

namespace InPro.Services;

/// <summary>
/// 隐私分类的密码散列与验证。SHA-256 + 16 字节随机盐，
/// 恒定时间比较防止时序攻击。
/// </summary>
public static class PrivacyService
{
    /// <summary>连续输错达到此次数后永久锁定分类（锁死后正确密码也无效）。</summary>
    public const int LockThreshold = 10;

    /// <summary>每连续输错 N 次提示一次（3/6/9 次）。</summary>
    public const int WarnEvery = 3;

    /// <summary>生成 16 字节随机盐的十六进制字符串。</summary>
    public static string NewSaltHex()
    {
        var salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        return Convert.ToHexString(salt);
    }

    /// <summary>计算 SHA-256（salt + password）的十六进制散列。</summary>
    public static string Hash(string password, string saltHex)
    {
        var salt = Convert.FromHexString(saltHex);
        var data = new byte[salt.Length + Encoding.UTF8.GetByteCount(password)];
        Buffer.BlockCopy(salt, 0, data, 0, salt.Length);
        Encoding.UTF8.GetBytes(password, 0, password.Length, data, salt.Length);
        return Convert.ToHexString(SHA256.HashData(data));
    }

    /// <summary>验证密码。恒定时间比较，防时序攻击。</summary>
    public static bool Verify(string password, string passwordHash, string saltHex)
    {
        if (string.IsNullOrEmpty(passwordHash) || string.IsNullOrEmpty(saltHex))
            return false;
        try
        {
            var expected = Convert.FromHexString(passwordHash);
            var actual = Convert.FromHexString(Hash(password, saltHex));
            return expected.Length == actual.Length
                && CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch
        {
            return false;
        }
    }
}
