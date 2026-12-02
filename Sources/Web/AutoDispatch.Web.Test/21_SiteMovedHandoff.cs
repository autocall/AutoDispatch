using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AutoDispatch.Web.Server.Identity;

namespace AutoDispatch.Web.Test;

/// <summary>
///     Пропуск со старого сайта (SiteMovedHandoff) без сервера. Token() собирает его так же, как V1 SiteMovedController </summary>
public class SiteMovedHandoff_Test {

    private const string Key = "test-key-0123456789-0123456789-0123";
    private const string Email = "user@example.com";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Test01_Valid() {
        Assert.Equal(Email, SiteMovedHandoff.Validate(Token(Key, "dispatch", Email, Now.AddMinutes(2)), Key, Now));
    }

    [Fact]
    public void Test02_UsedTwice() {
        var token = Token(Key, "dispatch", Email, Now.AddMinutes(2));
        Assert.Equal(Email, SiteMovedHandoff.Validate(token, Key, Now));
        Assert.Null(SiteMovedHandoff.Validate(token, Key, Now));
    }

    [Fact]
    public void Test03_WrongKey() {
        Assert.Null(SiteMovedHandoff.Validate(Token("other-key", "dispatch", Email, Now.AddMinutes(2)), Key, Now));
    }

    [Fact]
    public void Test04_Expired() {
        Assert.Null(SiteMovedHandoff.Validate(Token(Key, "dispatch", Email, Now.AddSeconds(-1)), Key, Now));
    }

    [Fact]
    public void Test05_TooLong() {
        Assert.Null(SiteMovedHandoff.Validate(Token(Key, "dispatch", Email, Now.AddHours(1)), Key, Now));
    }

    [Fact]
    public void Test06_OtherSite() {
        Assert.Null(SiteMovedHandoff.Validate(Token(Key, "v3", Email, Now.AddMinutes(2)), Key, Now));
    }

    [Fact]
    public void Test07_Tampered() {
        var token = Token(Key, "dispatch", Email, Now.AddMinutes(2));
        var forged = Token(Key, "dispatch", "admin@myautocall.net", Now.AddMinutes(2));
        // чужая подпись к подменённому email
        var mixed = forged[..forged.IndexOf('.')] + token[token.IndexOf('.')..];
        Assert.Null(SiteMovedHandoff.Validate(mixed, Key, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData(".")]
    [InlineData("abc.@@@")]
    public void Test08_Garbage(string token) {
        Assert.Null(SiteMovedHandoff.Validate(token, Key, Now));
    }

    [Fact]
    public void Test09_NoKey() {
        Assert.Null(SiteMovedHandoff.Validate(Token(Key, "dispatch", Email, Now.AddMinutes(2)), null, Now));
    }

    private static string Token(string key, string audience, string email, DateTimeOffset expires) {
        var payload = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            $"{audience}|{email}|{expires.ToUnixTimeSeconds()}|{Guid.NewGuid():N}"));
        var signature = Base64Url.EncodeToString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes(payload)));
        return $"{payload}.{signature}";
    }
}
