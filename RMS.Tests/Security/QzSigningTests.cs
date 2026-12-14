using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RMS.API.Authorization;
using RMS.API.Controllers;
using RMS.Application.DTOs;
using RMS.Application.Services;

namespace RMS.Tests.Security;

// Keys are generated for each test, written only to a temporary folder and deleted afterwards.
public class QzSigningTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rms-qz-test-").FullName;
    private readonly RSA _key = RSA.Create(2048);
    private readonly List<QzSigningService> _services = new();

    public void Dispose()
    {
        foreach (var service in _services) service.Dispose();
        _key.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // A SHA-256 hex string, the shape QZ Tray sends.
    private static string QzHash() => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes("""{"call":"printers.find","params":{},"timestamp":1}""")));

    private X509Certificate2 CreateCertificate(DateTimeOffset? notAfter = null)
    {
        var request = new CertificateRequest(
            "CN=RMS Test, O=RMS Test", _key, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1);
        var end = notAfter ?? DateTimeOffset.UtcNow.AddDays(1);
        return request.CreateSelfSigned(end.AddDays(-2), end);
    }

    private string Write(string relativeName, string content)
    {
        var path = Path.Combine(_folder, relativeName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private QzSigningService Service(string certificatePath, string keyPath, params string[] appFolders)
    {
        var service = new QzSigningService(
            new QzSigningOptions { CertificatePath = certificatePath, PrivateKeyPath = keyPath },
            appFolders, TimeProvider.System);
        _services.Add(service);
        return service;
    }

    private QzSigningService WorkingService()
    {
        using var certificate = CreateCertificate();
        return Service(
            Write("cert.pem", certificate.ExportCertificatePem()),
            Write("key.pem", _key.ExportPkcs8PrivateKeyPem()));
    }

    private static void AssertNotConfigured(QzSigningService service)
    {
        Assert.NotNull(service.Problem);

        var controller = new QzController(service);
        foreach (var result in new[]
                 {
                     controller.GetCertificate(),
                     controller.Sign(new QzSignRequestDto { ToSign = QzHash() })
                 })
        {
            var response = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, response.StatusCode);
            Assert.Equal("QZ_SIGNING_NOT_CONFIGURED", Assert.IsType<ErrorDto>(response.Value).Code);
        }
    }

    [Fact]
    public void Signature_VerifiesWithTheReturnedCertificate()
    {
        var controller = new QzController(WorkingService());
        var toSign = QzHash();

        var certificatePem = Assert.IsType<QzCertificateDto>(
            Assert.IsType<OkObjectResult>(controller.GetCertificate()).Value).Certificate;
        var signature = Assert.IsType<QzSignatureDto>(
            Assert.IsType<OkObjectResult>(controller.Sign(new QzSignRequestDto { ToSign = toSign })).Value).Signature;

        using var certificate = X509Certificate2.CreateFromPem(certificatePem);
        using var publicKey = certificate.GetRSAPublicKey()!;
        // SHA-512 over the hex TEXT, with no extra hashing by the server.
        Assert.True(publicKey.VerifyData(
            Encoding.ASCII.GetBytes(toSign), Convert.FromBase64String(signature),
            HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void CertificateFileThatAlsoHoldsTheKey_NeverReturnsTheKey()
    {
        using var certificate = CreateCertificate();
        var combined = _key.ExportPkcs8PrivateKeyPem() + "\n" + certificate.ExportCertificatePem();
        var path = Write("combined.pem", combined);

        var returned = Service(path, path).GetCertificatePem();

        Assert.NotNull(returned);
        Assert.StartsWith("-----BEGIN CERTIFICATE-----", returned);
        Assert.DoesNotContain("PRIVATE KEY", returned);
    }

    [Fact]
    public void NoPathsConfigured_IsNotConfigured() => AssertNotConfigured(Service("", ""));

    [Fact]
    public void MissingKeyFile_IsNotConfigured()
    {
        using var certificate = CreateCertificate();
        AssertNotConfigured(Service(
            Write("cert.pem", certificate.ExportCertificatePem()), Path.Combine(_folder, "absent.pem")));
    }

    [Fact]
    public void KeyThatDoesNotMatchTheCertificate_IsNotConfigured()
    {
        using var certificate = CreateCertificate();
        using var otherKey = RSA.Create(2048);
        AssertNotConfigured(Service(
            Write("cert.pem", certificate.ExportCertificatePem()),
            Write("key.pem", otherKey.ExportPkcs8PrivateKeyPem())));
    }

    [Fact]
    public void FileThatIsNotPem_IsNotConfiguredAndItsContentIsNotReported()
    {
        const string content = "not-a-key-marker";
        using var certificate = CreateCertificate();

        var service = Service(Write("cert.pem", certificate.ExportCertificatePem()), Write("key.pem", content));

        AssertNotConfigured(service);
        Assert.DoesNotContain(content, service.Problem);
        Assert.DoesNotContain(_folder, service.Problem);
    }

    [Fact]
    public void ExpiredCertificate_IsNotConfigured()
    {
        using var certificate = CreateCertificate(notAfter: DateTimeOffset.UtcNow.AddHours(-1));
        AssertNotConfigured(Service(
            Write("cert.pem", certificate.ExportCertificatePem()),
            Write("key.pem", _key.ExportPkcs8PrivateKeyPem())));
    }

    [Fact]
    public void KeyInsideTheApplicationFolder_IsNotConfigured()
    {
        using var certificate = CreateCertificate();
        AssertNotConfigured(Service(
            Write("cert.pem", certificate.ExportCertificatePem()),
            Write(Path.Combine("app", "keys", "key.pem"), _key.ExportPkcs8PrivateKeyPem()),
            Path.Combine(_folder, "app")));
    }

    [Fact]
    public void KeyInsideAFolderTreeWithGit_IsNotConfigured()
    {
        using var certificate = CreateCertificate();
        Directory.CreateDirectory(Path.Combine(_folder, "repo", ".git"));
        AssertNotConfigured(Service(
            Write("cert.pem", certificate.ExportCertificatePem()),
            Write(Path.Combine("repo", "a", "b", "key.pem"), _key.ExportPkcs8PrivateKeyPem())));
    }

    [Fact]
    public void RelativePath_IsNotConfigured() => AssertNotConfigured(Service("cert.pem", "key.pem"));

    [Theory]
    [InlineData("")]
    [InlineData("abc123")]
    [InlineData("000000000000000000000000000000000000000000000000000000000000000")]    // 63
    [InlineData("00000000000000000000000000000000000000000000000000000000000000000")]  // 65
    [InlineData("g000000000000000000000000000000000000000000000000000000000000000")]   // not hex
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000\n")] // trailing newline
    public void InputThatIsNot64HexCharacters_IsRejected(string toSign)
    {
        var service = WorkingService();

        var result = new QzController(service).Sign(new QzSignRequestDto { ToSign = toSign });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("QZ_INVALID_REQUEST", Assert.IsType<ErrorDto>(bad.Value).Code);
        Assert.Throws<ArgumentException>(() => service.Sign(toSign));
    }

    // Metadata only: this does not run the HTTP pipeline. A real 401 / 403 is checked by hand.
    [Fact]
    public void Controller_RequiresAPrintingRoleAndAllowsNoAnonymousAction()
    {
        var authorize = Assert.Single(typeof(QzController).GetCustomAttributes<AuthorizeAttribute>());
        Assert.Equal(RoleNames.AdminCashierKitchen, authorize.Roles);

        Assert.Empty(typeof(QzController).GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.All(typeof(QzController).GetMethods(), method =>
            Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>()));

        var limit = typeof(QzController).GetMethod(nameof(QzController.Sign))!
            .GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.Equal("QzSignRateLimit", limit?.PolicyName);
    }
}
