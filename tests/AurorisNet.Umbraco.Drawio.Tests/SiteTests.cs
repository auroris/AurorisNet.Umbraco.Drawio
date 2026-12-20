using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Drawio;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Manifest;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace AurorisNet.Umbraco.Drawio.Tests;

/// <summary>One site for the class's tests, which xunit runs one at a time.</summary>
public sealed class SiteFixture : IAsyncLifetime
{
    internal TestSite Site { get; private set; } = null!;
    internal HttpClient Http { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Site = await TestSite.StartAsync(new Dictionary<string, string?>
        {
            ["Drawio:WebRoot"] = "draw",
            ["Drawio:Libraries:0:Id"] = "site-shapes",
            ["Drawio:Libraries:0:Title"] = "Site shapes",
            ["Drawio:Libraries:0:Url"] = "/App_Plugins/Site/shapes.xml",
            ["Drawio:Plugins:0:Name"] = "siteplugin",
            ["Drawio:Plugins:0:Url"] = "/App_Plugins/Site/plugin.js",
        }, TestContext.Current.CancellationToken, configurePipeline: app => app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/media/private"))
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            else await next(context);
        }));
        Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = Site.Address };
    }

    public async ValueTask DisposeAsync()
    {
        Http?.Dispose();
        if (Site is not null) await Site.DisposeAsync();
    }
}

/// <summary>Registers a script contributor through a composer, as a site's own layer would.</summary>
public sealed class TestContributorComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) => builder.Services.AddSingleton<IDrawioScriptContributor, TestContributor>();

    private sealed class TestContributor : IDrawioScriptContributor
    {
        public string? PreConfig(DrawioScriptContext context) => $"window.SITE_CONFIG={{dataUrl:{DrawioScriptContext.Literal(context.SitePath + "/data/")}}};";
    }
}

/// <summary>
/// Registers the package by hand as well, as the usage guide tells a site without composer discovery to do. It runs after
/// the package's own composer and refuses to stand in for it, so every site here is still set up by discovery.
/// </summary>
[ComposeAfter(typeof(DrawioComposer))]
public sealed class ManualRegistrationComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        if (builder.Services.All(service => service.ServiceType != typeof(DiagramMediaRetention)))
            throw new InvalidOperationException("Composer discovery did not register the package.");
        builder.AddDrawio();
    }
}

/// <summary>A composed site: the installed schema, the editor, the media proxy and redirect, and the cleanup.</summary>
public sealed partial class SiteTests(SiteFixture fixture) : IClassFixture<SiteFixture>
{
    private TestSite Site => fixture.Site;
    private HttpClient Http => fixture.Http;
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Umbraco's package importer provisions the diagram definitions and the upload folder.</summary>
    [Fact]
    public async Task A_fresh_site_has_the_diagram_definitions_and_upload_folder()
    {
        var folder = Assert.Single(Site.Services.GetRequiredService<IMediaService>().GetRootMedia(), item => item.Key == DiagramMediaFolder.Key);
        Assert.Equal("diagrams", folder.Name);
        Assert.Equal(Constants.Conventions.MediaTypes.Folder, folder.ContentType.Alias);
        using var settings = JsonDocument.Parse(await Http.GetStringAsync("/draw/settings", Cancel));
        Assert.Equal(folder.Key, settings.RootElement.GetProperty("diagramFolderId").GetGuid());

        var dataType = await Site.Services.GetRequiredService<IDataTypeService>().GetAsync(DrawioInstallation.DataTypeKey);
        Assert.NotNull(dataType);
        Assert.Equal(Constants.PropertyEditors.Aliases.MediaPicker3, dataType.EditorAlias);
        Assert.Equal("AurorisNet.Drawio.Editor", dataType.EditorUiAlias);
        Assert.Equal(DrawioInstallation.MediaTypeKey.ToString(), dataType.ConfigurationData["filter"]?.ToString());

        var mediaType = await Site.Services.GetRequiredService<IMediaTypeService>().GetAsync(DrawioInstallation.MediaTypeKey);
        Assert.NotNull(mediaType);
        Assert.Equal(["drawioMap", "drawioSource", "drawioSvg", "umbracoFile"], mediaType.PropertyTypes.Select(p => p.Alias).Order());
        var element = Site.Services.GetRequiredService<IContentTypeService>().Get(DrawioInstallation.ElementTypeKey);
        Assert.NotNull(element);
        Assert.True(element.IsElement);
        Assert.Equal(DrawioInstallation.ElementTypeAlias, element.Alias);
        Assert.Equal(dataType.Id, element.PropertyTypes.Single(p => p.Alias == "image").DataTypeId);
        Assert.Equal(Constants.PropertyEditors.Aliases.TextBox, element.PropertyTypes.Single(p => p.Alias == "caption").PropertyEditorAlias);
        Assert.Equal(Constants.PropertyEditors.Aliases.TextBox, element.PropertyTypes.Single(p => p.Alias == "altText").PropertyEditorAlias);
        var format = await Site.Services.GetRequiredService<IDataTypeService>().GetAsync(element.PropertyTypes.Single(p => p.Alias == "format").DataTypeKey);
        Assert.NotNull(format);
        Assert.Equal("PNG", format.ConfigurationData["labelOff"].ToString());
        Assert.Equal("SVG", format.ConfigurationData["labelOn"].ToString());
        var viewer = element.PropertyTypes.Single(p => p.Alias == "openInViewer");
        Assert.Equal("Umbraco.TrueFalse", viewer.PropertyEditorAlias);
        Assert.Equal("Umb.PropertyEditorUi.Toggle", (await Site.Services.GetRequiredService<IDataTypeService>().GetAsync(viewer.DataTypeKey))?.EditorUiAlias);
        Assert.Equal("Umbraco.MultiUrlPicker", element.PropertyTypes.Single(p => p.Alias == "link").PropertyEditorAlias);
        Assert.NotNull(Site.Services.GetRequiredService<IRelationService>().GetRelationTypeByAlias(DiagramMediaRetention.RelationAlias));
    }

    /// <summary>The backoffice finds the package's manifest, and the block views are compiled into the package.</summary>
    [Fact]
    public async Task The_manifest_and_views_are_registered()
    {
        var manifests = await Site.Services.GetRequiredService<IPackageManifestService>().GetAllPackageManifestsAsync();
        Assert.Contains(manifests, manifest => manifest.Id == DrawioInstallation.Identifier);
        using var response = await Http.GetAsync(DrawioPaths.Plugin + "/editor.js", Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var views = new ViewsFeature();
        Site.Services.GetRequiredService<ApplicationPartManager>().PopulateFeature(views);
        var paths = views.ViewDescriptors.Select(view => view.RelativePath).ToArray();
        Assert.Contains("/Views/Partials/Drawio/Diagram.cshtml", paths);
        Assert.Contains("/Views/Partials/blockgrid/Components/drawioDiagram.cshtml", paths);
        Assert.Contains("/Views/Partials/blocklist/Components/drawioDiagram.cshtml", paths);
    }

    /// <summary>
    /// <see cref="ManualRegistrationComposer"/> has called AddDrawio a second time. A second pipeline filter would run every
    /// media and editor request through the package twice.
    /// </summary>
    [Fact]
    public void Registering_the_package_twice_changes_nothing()
    {
        var filters = Site.Services.GetRequiredService<IOptions<UmbracoPipelineOptions>>().Value.PipelineFilters;
        Assert.Single(filters, filter => filter.Name == "Drawio");
    }

    /// <summary>The editor's files come from Drawio:WebRoot, with the header that tells an IIS operator where they came from.</summary>
    [Fact]
    public async Task The_editor_is_served_from_the_web_root()
    {
        using (var folder = await Http.GetAsync("/draw?lang=fr", Cancel))
        {
            Assert.Equal(HttpStatusCode.Redirect, folder.StatusCode);
            Assert.Equal("/draw/?lang=fr", folder.Headers.Location!.OriginalString);
        }
        using (var index = await Http.GetAsync("/draw/", Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, index.StatusCode);
            Assert.Contains("<title>draw.io</title>", await index.Content.ReadAsStringAsync(Cancel));
            Assert.Equal(DrawioPaths.HostHeader, Assert.Single(index.Headers.GetValues("X-Drawio-Host")));
        }
        using (var app = await Http.GetAsync("/draw/js/app.min.js", Cancel))
            Assert.Equal("var App={};", await app.Content.ReadAsStringAsync(Cancel));

        foreach (var blocked in new[] { "/draw/js/app.min.js.map", "/draw/WEB-INF/web.xml", "/draw/web-inf/web.xml", "/draw/WEB-INF./web.xml", "/draw/.gitignore", "/draw/missing.js" })
        {
            using var response = await Http.GetAsync(blocked, Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, blocked);
            Assert.Equal(DrawioPaths.HostHeader, Assert.Single(response.Headers.GetValues("X-Drawio-Host")));
        }
        using var post = await Http.PostAsync("/draw/", new StringContent(""), Cancel);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
    }

    /// <summary>The application answers for the configuration scripts, never the web app's stock copies.</summary>
    [Fact]
    public async Task The_configuration_scripts_carry_the_settings_and_contributions()
    {
        using var pre = await Http.GetAsync("/draw/js/PreConfig.js", Cancel);
        Assert.Equal(HttpStatusCode.OK, pre.StatusCode);
        Assert.Equal("text/javascript", pre.Content.Headers.ContentType!.MediaType);
        Assert.Equal(DrawioPaths.HostHeader, Assert.Single(pre.Headers.GetValues("X-Drawio-Host")));
        var script = await pre.Content.ReadAsStringAsync(Cancel);
        Assert.DoesNotContain("// stock", script);
        Assert.Contains("window.DRAWIO_PUBLIC_BUILD=true;", script);
        Assert.Contains("\"defaultLibraries\":\"general;uml;er;bpmn;flowchart;basic;arrows2;site-shapes\"", script);
        Assert.Contains("\"url\":\"/App_Plugins/Site/shapes.xml\"", script);
        Assert.Contains("window.SITE_CONFIG={dataUrl:\"/data/\"};", script);

        using var post = await Http.GetAsync("/draw/js/postconfig.js", Cancel);
        var postScript = await post.Content.ReadAsStringAsync(Cancel);
        Assert.Contains("App.pluginRegistry[\"siteplugin\"]=\"/App_Plugins/Site/plugin.js\";App.loadPlugins([\"siteplugin\"]);", postScript);

        using var head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/draw/js/PreConfig.js"), Cancel);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);

        // The site's own file of the same name follows the generated script, on its own line and after a semicolon.
        var folder = Directory.CreateDirectory(Path.Combine(Site.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath,
            "App_Plugins", "AurorisNet.Drawio"));
        var siteScript = Path.Combine(folder.FullName, "PostConfig.js");
        await System.IO.File.WriteAllTextAsync(siteScript, "window.SITE_LOADED=true;", Cancel);
        try
        {
            Assert.Equal(postScript + "\n;\nwindow.SITE_LOADED=true;", await Http.GetStringAsync("/draw/js/PostConfig.js", Cancel));
            Assert.Equal(script, await Http.GetStringAsync("/draw/js/PreConfig.js", Cancel));
        }
        finally { System.IO.File.Delete(siteScript); }
    }

    /// <summary>The proxy returns media files as bytes or Base64, and nothing outside the media store.</summary>
    [Fact]
    public async Task The_proxy_reads_media_files()
    {
        var media = Site.Services.GetRequiredService<MediaFileManager>().FileSystem;
        var bytes = Encoding.UTF8.GetBytes("<mxfile><diagram>proxy</diagram></mxfile>");
        media.AddFile("proxytest/plan.drawio", new MemoryStream(bytes), overrideIfExists: true);

        using var client = new HttpClient { BaseAddress = Site.Address };
        using (var raw = await client.GetAsync("/draw/proxy?url=media/proxytest/plan.drawio", Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, raw.StatusCode);
            Assert.Equal(bytes, await raw.Content.ReadAsByteArrayAsync(Cancel));
            Assert.Equal("nosniff", Assert.Single(raw.Headers.GetValues("X-Content-Type-Options")));
        }
        using (var encoded = await client.GetAsync("/draw/proxy?url=media/proxytest/plan.drawio&base64=1", Cancel))
        {
            var text = await encoded.Content.ReadAsStringAsync(Cancel);
            Assert.Equal(Convert.ToBase64String(bytes), text);
            Assert.Equal(text.Length, encoded.Content.Headers.ContentLength);
        }
        foreach (var (url, status) in new[]
        {
            ("media/proxytest/missing.drawio", HttpStatusCode.NotFound),
            ("media/../appsettings.json", HttpStatusCode.BadRequest),
            ("media/proxytest/../../umbraco.db.png", HttpStatusCode.BadRequest),
            ("https://example.com/media/a.png", HttpStatusCode.BadRequest),
            ("media/proxytest/plan.txt", HttpStatusCode.BadRequest),
        })
        {
            using var response = await client.GetAsync("/draw/proxy?url=" + Uri.EscapeDataString(url), Cancel);
            Assert.True(response.StatusCode == status, $"{url}: {response.StatusCode}");
        }
        media.AddFile("proxytest/étage A+B.drawio", new MemoryStream(bytes), overrideIfExists: true);
        var named = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("/draw/proxy", "url", "media/proxytest/étage A+B.drawio");
        Assert.Equal(bytes, await client.GetByteArrayAsync(named, Cancel));
        using var original = new HttpRequestMessage(HttpMethod.Get, "/media/proxytest/plan.drawio");
        original.Headers.Accept.ParseAdd("application/xml");
        using var native = await Http.SendAsync(original, Cancel);
        Assert.Equal(HttpStatusCode.OK, native.StatusCode);
        Assert.Equal("application/xml", native.Content.Headers.ContentType!.MediaType);
        Assert.Equal(bytes, await native.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Contains("Accept", native.Headers.Vary);
    }

    /// <summary>
    /// The editor decodes whatever it receives as the whole diagram. A range or a validator that reached the media
    /// pipeline would come back as a part of the file, or as "not modified" with no file at all.
    /// </summary>
    [Theory]
    [InlineData("raw")]
    [InlineData("base64")]
    public async Task Diagram_reads_return_the_whole_file_to_ranged_and_conditional_requests(string format)
    {
        var bytes = Encoding.UTF8.GetBytes("<mxfile><diagram>headers</diagram></mxfile>");
        Site.Services.GetRequiredService<MediaFileManager>().FileSystem.AddFile($"headertest/{format}.drawio", new MemoryStream(bytes), overrideIfExists: true);
        var expected = format == "raw" ? bytes : Encoding.ASCII.GetBytes(Convert.ToBase64String(bytes));

        // The file's own validators, as a browser that fetched the file earlier holds them.
        using var plain = new HttpRequestMessage(HttpMethod.Get, $"/media/headertest/{format}.drawio");
        plain.Headers.Accept.ParseAdd("application/xml");
        using var original = await Http.SendAsync(plain, Cancel);
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        var tag = Assert.IsType<EntityTagHeaderValue>(original.Headers.ETag);
        var modified = Assert.IsType<DateTimeOffset>(original.Content.Headers.LastModified);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/media/headertest/{format}.drawio?drawio={format}");
        request.Headers.Range = new RangeHeaderValue(0, 3);
        request.Headers.IfNoneMatch.Add(tag);
        request.Headers.IfModifiedSince = modified;
        using var response = await Http.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, await response.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(expected.Length, response.Content.Headers.ContentLength);
        Assert.Equal(format == "raw" ? "application/octet-stream" : "text/plain", response.Content.Headers.ContentType!.MediaType);
        // The answer describes the encoded copy, so it carries none of the file's validators and is not kept.
        Assert.Null(response.Headers.ETag);
        Assert.Null(response.Content.Headers.LastModified);
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        var cache = Assert.IsType<CacheControlHeaderValue>(response.Headers.CacheControl);
        Assert.True(cache.NoStore);
        Assert.True(cache.Private);

        using var head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, $"/media/headertest/{format}.drawio?drawio={format}"), Cancel);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(expected.Length, head.Content.Headers.ContentLength);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(Cancel));
    }

    [Theory]
    [InlineData("GET", "0")]
    [InlineData("HEAD", "1")]
    public async Task Diagram_reads_honor_the_canonical_media_policy(string method, string base64)
    {
        using var client = new HttpClient { BaseAddress = Site.Address };
        using var request = new HttpRequestMessage(new HttpMethod(method), $"/draw/proxy?url=media/private/plan.png&base64={base64}");
        using var response = await client.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("/media/private/plan.png", response.RequestMessage!.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("GET", "raw")]
    [InlineData("HEAD", "base64")]
    public async Task Oversized_media_is_rejected_before_the_body_is_sent(string method, string format)
    {
        var root = Site.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        var folder = Directory.CreateDirectory(Path.Combine(root, "media", "limits"));
        using (var file = System.IO.File.Create(Path.Combine(folder.FullName, "large.drawio")))
            file.SetLength(DrawioPaths.MaxBase64Bytes + 1);
        using var request = new HttpRequestMessage(new HttpMethod(method), "/media/limits/large.drawio?drawio=" + format);
        using var response = await Http.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Cancel));
    }

    /// <summary>A link to a .drawio media file opens it in the editor.</summary>
    [Fact]
    public async Task Drawio_media_links_open_the_editor()
    {
        using var response = await Http.GetAsync("/media/proxytest/plan.drawio", Cancel);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/draw/editor?url=%2Fmedia%2Fproxytest%2Fplan.drawio", response.Headers.Location!.OriginalString);
        // The same address answers the editor with XML, so a cache must not hand one answer to the other request.
        Assert.Contains("Accept", response.Headers.Vary);
        using var withQuery = await Http.GetAsync("/media/proxytest/plan.drawio?version=A%2BB", Cancel);
        var editor = new Uri(Site.Address, withQuery.Headers.Location!);
        Assert.Equal("/media/proxytest/plan.drawio?version=A%2BB", Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(editor.Query)["url"]);
    }

    // A 1×1 PNG, so the image cropper's size detection has a real file to read.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
}
