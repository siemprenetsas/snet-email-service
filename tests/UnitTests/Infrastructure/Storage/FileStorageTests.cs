using System.Net;

using Amazon;
using Amazon.Runtime;
using Amazon.S3;

using Core.Infrastructure.Storage;

using Microsoft.Extensions.Options;

namespace UnitTests.Infrastructure.Storage;

public sealed class FileStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "storage-tests-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StorageOptions Options(StorageProvider provider = StorageProvider.Local) => new()
    {
        Provider = provider,
        Local = { RootPath = _root },
        Public = { Bucket = "media-bucket", BaseUrl = "https://media.example.com/" },
        Private = { Bucket = "files-bucket" },
        S3 = { Region = "us-east-1" },
    };

    [Theory]
    [InlineData("templates/2026/12/abc.png", true)]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e/contacts/2026/12/abc.csv", true)]
    [InlineData("../secret.txt", false)]
    [InlineData("templates/../../secret", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("templates\\..\\x.png", false)]
    [InlineData("Templates/X.PNG", false)]
    [InlineData("templates//x.png", false)]
    [InlineData("", false)]
    public void Keys_OnlyAcceptServerGeneratedShapes(string key, bool valid) => StorageKeys.IsValid(key).ShouldBe(valid);

    [Fact]
    public void Keys_PublicHasNoTenantAndIsUnguessable()
    {
        var now = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
        string key = StorageKeys.Public("templates", ".png", now);
        key.ShouldStartWith("templates/2026/12/");
        key.ShouldEndWith(".png");
        key.Length.ShouldBe("templates/2026/12/".Length + 32 + 4);
        StorageKeys.IsValid(key).ShouldBeTrue();
        StorageKeys.Public("templates", ".png", now).ShouldNotBe(key);
        StorageKeys.IsValid(StorageKeys.Private(Guid.NewGuid(), "contacts", ".csv", now)).ShouldBeTrue();
    }

    [Fact]
    public async Task Local_StoresReadsAndDeletesInsideItsStore()
    {
        var storage = new LocalFileStorage(Microsoft.Extensions.Options.Options.Create(Options()));
        const string key = "templates/2026/12/abc.png";
        await using (var content = new MemoryStream([1, 2, 3]))
        {
            await storage.UploadAsync(FileStore.Public, key, content, "image/png", Ct);
        }

        storage.TryGetPublicFile(key, out string path).ShouldBeTrue();
        path.ShouldStartWith(Path.Combine(_root, "public"));
        await using (Stream read = await storage.OpenReadAsync(FileStore.Public, key, Ct))
        {
            read.ReadByte().ShouldBe(1);
        }

        storage.GetPublicUrl(key).ShouldBe(new Uri("https://media.example.com/templates/2026/12/abc.png"));
        storage.TryGetPublicFile("templates/2026/12/missing.png", out _).ShouldBeFalse();
        storage.TryGetPublicFile("../private/x.png", out _).ShouldBeFalse();
        await Should.ThrowAsync<ArgumentException>(() => storage.OpenReadAsync(FileStore.Private, "../public/x", Ct));

        await storage.DeleteAsync(FileStore.Public, key, Ct);
        storage.TryGetPublicFile(key, out _).ShouldBeFalse();
    }

    [Fact]
    public async Task S3_UploadsPublicObjectsImmutableAndWithoutAcl()
    {
        var handler = new RecordingHandler();
        using var client = new AmazonS3Client(new BasicAWSCredentials("AKIDEXAMPLE", "secret"),
            new AmazonS3Config { RegionEndpoint = RegionEndpoint.USEast1, HttpClientFactory = new FakeFactory(handler) });
        var storage = new S3FileStorage(client, Microsoft.Extensions.Options.Options.Create(Options(StorageProvider.S3)));

        await using (var content = new MemoryStream([1, 2, 3]))
        {
            await storage.UploadAsync(FileStore.Public, "templates/2026/12/abc.png", content, "image/png", Ct);
        }

        await storage.DeleteAsync(FileStore.Private, "x/contacts/2026/12/a.csv", Ct);

        RecordedRequest put = handler.Requests[0];
        put.Method.ShouldBe(HttpMethod.Put);
        put.Uri.Host.ShouldStartWith("media-bucket.");
        put.Uri.AbsolutePath.ShouldBe("/templates/2026/12/abc.png");
        put.Headers["Content-Type"].ShouldBe("image/png");
        put.Headers["Cache-Control"].ShouldBe(S3FileStorage.PublicCacheControl);
        put.Headers["Content-Disposition"].ShouldBe("inline");
        put.Headers.Keys.ShouldNotContain(h => h.StartsWith("x-amz-acl", StringComparison.OrdinalIgnoreCase) ||
            h.StartsWith("x-amz-grant", StringComparison.OrdinalIgnoreCase));

        RecordedRequest delete = handler.Requests[1];
        delete.Method.ShouldBe(HttpMethod.Delete);
        delete.Uri.Host.ShouldStartWith("files-bucket.");
        storage.GetPublicUrl("templates/2026/12/abc.png").ShouldBe(new Uri("https://media.example.com/templates/2026/12/abc.png"));
    }

    [Fact]
    public void Options_RequireBucketsRegionAndHttpsForS3()
    {
        var validator = new StorageOptionsValidator();
        validator.Validate(null, Options()).Succeeded.ShouldBeTrue();
        validator.Validate(null, Options(StorageProvider.S3)).Succeeded.ShouldBeTrue();

        StorageOptions invalid = Options(StorageProvider.S3);
        invalid.Public.BaseUrl = "http://media.example.com";
        invalid.Private.Bucket = null;
        invalid.S3.Region = null;
        ValidateOptionsResult result = validator.Validate(null, invalid);
        result.Failed.ShouldBeTrue();
        result.Failures!.Count().ShouldBe(3);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, headers));
            var response = new HttpResponseMessage(request.Method == HttpMethod.Delete ? HttpStatusCode.NoContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([]),
            };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"etag\"");
            return Task.FromResult(response);
        }
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => true;
    }
}
