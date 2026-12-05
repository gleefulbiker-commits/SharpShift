using Azure;
using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using SharpShift.Inventory.Core.Interfaces;
using SharpShift.Inventory.Core.Licensing;
using SharpShift.Inventory.Licensing.Server;
using SharpShift.LoggerMessages;
using StackExchange.Redis;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

//static async Task<IResult> Main(string[] args)
//{
    var services = new ServiceCollection();
    services.AddLogging(builder =>
    {
        builder.SetMinimumLevel(LogLevel.Information);
        builder.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        });
    });

    using var provider = services.BuildServiceProvider();
    var loggerFactory = provider.GetRequiredService<ILoggerFactory>();
    var logger = loggerFactory.CreateLogger("SharpShift.Inventory.Licensing.Server");

#if DEBUG
    Environment.SetEnvironmentVariable("SHARPSHIFT_LICENSE_PUBLIC_KEY_PATH", "C:\\secure\\license-public-key.pem");
    Environment.SetEnvironmentVariable("SHARPSHIFT_LICENSE_SIGNING_KEY_PATH", "c:/secure/issuer-private.pem");
    Environment.SetEnvironmentVariable("SHARPSHIFT_LICENSE_STATUS_FILE", "C:\\secure\\status.json");
    Environment.SetEnvironmentVariable("SHARPSHIFT_LICENSE_REDIS_CONNECTION", "localhost:6379");
    Environment.SetEnvironmentVariable("KEY_VAULT_NAME", "sharpshift-kv");
    Environment.SetEnvironmentVariable("PUBLIC_KEY_NAME", "public-key-pem");
    Environment.SetEnvironmentVariable("PRIVATE_KEY_NAME", "private-key-pem");
#endif

    var publicKeyPath = RequiredSetting("SHARPSHIFT_LICENSE_PUBLIC_KEY_PATH");
    var signingKeyPath = RequiredSetting("SHARPSHIFT_LICENSE_SIGNING_KEY_PATH");
    var statusFilePath = RequiredSetting("SHARPSHIFT_LICENSE_STATUS_FILE");
    var redisConnectionString = RequiredSetting("SHARPSHIFT_LICENSE_REDIS_CONNECTION");

    var publicKey = await LicenseVerifier.LoadPublicKeyAsync(await File.ReadAllTextAsync(publicKeyPath));
    var privateKey = await LicenseVerifier.LoadPublicKeyAsync(await File.ReadAllTextAsync(signingKeyPath));
    var signingKey = await LoadSigningKeyAsync(logger, signingKeyPath, publicKey, privateKey);
    //var signingKey = ECDsa.Create();
    //signingKey.ImportFromPem(await File.ReadAllTextAsync(signingKeyPath));
    //if (signingKey.KeySize != 256)
    //    throw new CryptographicException("The licensing signing key must use ECDSA P-256.");
    //var signingPublicKey = signingKey.ExportParameters(false);
    //var pinnedPublicKey = publicKey.ExportParameters(false);
    //if (!CryptographicOperations.FixedTimeEquals(signingPublicKey.Q.X!, pinnedPublicKey.Q.X!)
    //    || !CryptographicOperations.FixedTimeEquals(signingPublicKey.Q.Y!, pinnedPublicKey.Q.Y!))
    //{
    //    signingKey.Dispose();
    //    publicKey.Dispose();
    //    throw new CryptographicException("The server signing key does not match the pinned public key.");
    //}

    var redis = await ConnectionMultiplexer.ConnectAsync(redisConnectionString);
    var database = redis.GetDatabase();
    var verifier = new LicenseVerifier(publicKey);
    var validator = new LicenseValidator(verifier);
    var replayStore = new RedisRunTokenReplayStore(database);
    var runService = new LicenseRunService(signingKey, validator, replayStore);
    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var builder = WebApplication.CreateBuilder(args);
    var app = builder.Build();

    app.MapGet("/status/{licenseId}", async (string licenseId, HttpContext context, ILogger<Program> logger) =>
    {
        try
        {
            var status = await ReadStatusAsync(statusFilePath, jsonOptions);
            if (status.Licenses is null
                || status.Licenses.Any(entry => entry is null || string.IsNullOrWhiteSpace(entry.LicenseId))
                || !verifier.VerifyStatusSignature(status))
            {
                LogMessages.LicenseInvalidStatusSignature(logger, licenseId);
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            context.Response.Headers.CacheControl = "public, max-age=3600";
            LogMessages.LicenseStatusServed(logger, licenseId);
            return Results.Json(status, jsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            LogMessages.LicenseStatusUnavailable(logger, licenseId);
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    });

    app.MapPost("/run-tokens", async (RunTokenRequest request, ILogger<Program> logger) =>
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            var status = await ReadStatusAsync(statusFilePath, jsonOptions);
            var token = await runService.IssueRunTokenAsync(request, status, now);
            if (token is null)
            {
                LogMessages.LicenseRejectedOrReplayed(logger, request?.LicenseId ?? "unknown");
                return Results.Unauthorized();
            }

            LogMessages.LicenseAuthorized(logger, token.LicenseId);
            return Results.Json(token, jsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            LogMessages.LicenseStatusUnavailable(logger, request?.LicenseId ?? "unknown");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        catch (RedisException)
        {
            logger.LogError("LicenseId {LicenseId} outcome {Outcome}", request?.LicenseId ?? "unknown", "replay-store-unavailable");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    });

    app.MapPost("/output-signatures", async (HttpRequest httpRequest, OutputSignatureRequest request, ILogger<Program> logger) =>
    {
        if (request is null || !TryReadToken(httpRequest, jsonOptions, out var token))
        {
            LogMessages.LicenseInvalidStatusSignature(logger, request?.LicenseId ?? "unknown");
            return Results.Unauthorized();
        }

        try
        {
            var status = await ReadStatusAsync(statusFilePath, jsonOptions);
            var receipt = await runService.SignOutputAsync(token, request, status, DateTimeOffset.UtcNow);
            if (receipt is null)
            {
                LogMessages.LicenseRejectedOrReplayed(logger, request.LicenseId);
                return Results.Conflict();
            }

            LogMessages.LicenseOutputSigned(logger, receipt.LicenseId);
            return Results.Json(receipt, jsonOptions);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            LogMessages.LicenseStatusUnavailable(logger, request?.LicenseId ?? "unknown");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        catch (RedisException)
        {
            LogMessages.LicenseReplayStoreUnavailable(logger, request?.LicenseId ?? "unknown");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    });

try
    {
        await app.RunAsync();
    }
    finally
    {
        signingKey.Dispose();
        verifier.Dispose();
        await redis.DisposeAsync();
    }

    return StatusCodes.Status200OK;
//}

static string RequiredSetting(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Required environment variable '{name}' is not configured.");

static async Task<SignedLicenseStatusDocument> ReadStatusAsync(string path, JsonSerializerOptions options)
{
    await using var stream = File.OpenRead(path);
    var statusDocument = await JsonSerializer.DeserializeAsync<SignedLicenseStatusDocument>(stream, options)
        ?? throw new JsonException("Status document is empty.");
    return statusDocument;
}

static bool TryReadToken(HttpRequest request, JsonSerializerOptions options, out RunToken token)
{
    token = new RunToken();
    var authorization = request.Headers.Authorization.ToString();
    if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        return false;

    try
    {
        var bytes = Convert.FromBase64String(authorization[7..]);
        token = JsonSerializer.Deserialize<RunToken>(bytes, options)!;
        return token is not null;
    }
    catch (FormatException)
    {
        return false;
    }
    catch (JsonException)
    {
        return false;
    }
}

static async Task<ECDsa> LoadSigningKeyAsync(ILogger logger, string signingKeyPath, ECDsa localPublicECDsa, ECDsa localPrivateECDsa)
{
    string? vaultName = Environment.GetEnvironmentVariable("KEY_VAULT_NAME");
    string? portalPublicKeyName = Environment.GetEnvironmentVariable("PUBLIC_KEY_NAME");
    string? portalPrivateKeyName = Environment.GetEnvironmentVariable("PRIVATE_KEY_NAME");

    if (string.IsNullOrWhiteSpace(vaultName) ||
        !Regex.IsMatch(vaultName, @"\A[a-zA-Z0-9][a-zA-Z0-9-]{1,22}[a-zA-Z0-9]\z") ||
        vaultName.Contains("--"))
    {
        Console.Error.WriteLine("Set KEY_VAULT_NAME to a valid Azure Key Vault name.");
        return null!;
    }

    if (string.IsNullOrWhiteSpace(portalPublicKeyName) ||
        !Regex.IsMatch(portalPublicKeyName, @"\A[a-zA-Z0-9-]{1,127}\z"))
    {
        Console.Error.WriteLine("Set PUBLIC_KEY_NAME to a valid Key Vault key name.");
        return null!;
    }

    if (string.IsNullOrWhiteSpace(portalPrivateKeyName) ||
        !Regex.IsMatch(portalPrivateKeyName, @"\A[a-zA-Z0-9-]{1,127}\z"))
    {
        Console.Error.WriteLine("Set PRIVATE_KEY_NAME to a valid Key Vault key name.");
        return null!;
    }

    var vaultUri = new Uri($"https://{vaultName}.vault.azure.net/");
    var client = new KeyClient(vaultUri, new DefaultAzureCredential());

    try
    {
        // Omitting the version retrieves the latest version of the key.
        //var portalPublicKey = await client.GetKeyAsync(portalPublicKeyName);
        //var portalPrivateKey = await client.GetKeyAsync(portalPrivateKeyName);

        //var portalPublicECDsa = portalPublicKey.Value.Key.ToECDsa();
        //if (portalPublicECDsa.KeySize != 256)
        //    throw new CryptographicException("The licensing signing key must use ECDSA P-256.");

        //var portalPrivateECDsa = portalPrivateKey.Value.Key.ToECDsa();
        //if(portalPrivateECDsa.KeySize != 256)
        //    throw new CryptographicException("The pinned public key must use ECDSA P-256.");

        var localPublicParams = localPublicECDsa.ExportParameters(false);
        var localPrivateParams = localPrivateECDsa.ExportParameters(false);
        //var portalPublicParams = portalPublicECDsa.ExportParameters(false);
        //var portalPrivateParams = portalPrivateECDsa.ExportParameters(false);
        if (!CryptographicOperations.FixedTimeEquals(localPublicParams.Q.X!, localPrivateParams.Q.X!)
            || !CryptographicOperations.FixedTimeEquals(localPublicParams.Q.Y!, localPrivateParams.Q.Y!))
        {
            //portalPublicECDsa.Dispose();
            //portalPrivateECDsa.Dispose();
            localPublicECDsa.Dispose();
            localPrivateECDsa.Dispose();
            throw new CryptographicException("The server signing key does not match the pinned public key.");
        }

        return localPrivateECDsa;
        ;
    }
    catch (AuthenticationFailedException ex)
    {
        logger.LogCritical($"Azure authentication failed: {ex.Message}");
        return null!;
    }
    catch (RequestFailedException ex)
    {
        logger.LogCritical($"Key Vault request failed (HTTP {ex.Status}, {ex.ErrorCode}): {ex.Message}");
        return null!;
    }
}
