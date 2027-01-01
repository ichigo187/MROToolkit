using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using MROToolkit.Update;
using Xunit;

namespace MROToolkit.Tests;

public class UpdateCheckerTests
{
    [Fact]
    public void AlphaPrereleaseIsOlderThanStableSameVersion()
    {
        Assert.True(UpdateVersion.Compare("0.1.1alpha14", "0.1.1") < 0);
        Assert.True(UpdateVersion.Compare("0.1.1", "0.1.1alpha14") > 0);
        Assert.False(UpdateVersion.IsNewer("0.1.1alpha14", "0.1.1"));
        Assert.True(UpdateVersion.IsNewer("0.1.1", "0.1.1alpha14"));
    }

    [Fact]
    public void AlphaPrereleaseNumbersCompareNumerically()
    {
        Assert.True(UpdateVersion.IsNewer("0.1.1alpha14", "0.1.1alpha13"));
        Assert.True(UpdateVersion.IsNewer("0.1.1alpha10", "0.1.1alpha9"));
        Assert.False(UpdateVersion.IsNewer("0.1.1alpha9", "0.1.1alpha10"));
    }

    [Fact]
    public void StableReleaseIsNotOfferedAsDowngradeToAlpha()
    {
        const string json = """
            [
              {
                "tag_name": "0.1.1alpha14",
                "draft": false,
                "published_at": "2026-12-28T00:00:00Z",
                "html_url": "https://github.com/xmsjx/MROToolkit/releases/tag/0.1.1alpha14",
                "body": "notes",
                "assets": [
                  {
                    "name": "MRT-0.1.1alpha14-update.zip",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/0.1.1alpha14/MRT-0.1.1alpha14-update.zip",
                    "size": 456
                  }
                ]
              }
            ]
            """;

        var info = UpdateChecker.ParseGitHubReleases(json, "0.1.1");

        Assert.NotNull(info);
        Assert.False(info!.UpdateAvailable);
    }

    [Fact]
    public void Alpha14ReleaseIsOfferedToAlpha13()
    {
        const string json = """
            [
              {
                "tag_name": "0.1.1alpha14",
                "draft": false,
                "published_at": "2026-12-28T00:00:00Z",
                "html_url": "https://github.com/xmsjx/MROToolkit/releases/tag/0.1.1alpha14",
                "body": "notes",
                "assets": [
                  {
                    "name": "MRT-0.1.1alpha14-update.zip",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/0.1.1alpha14/MRT-0.1.1alpha14-update.zip",
                    "size": 456
                  }
                ]
              }
            ]
            """;

        var info = UpdateChecker.ParseGitHubReleases(json, "0.1.1alpha13");

        Assert.NotNull(info);
        Assert.True(info!.UpdateAvailable);
        Assert.Equal("0.1.1alpha14", info.LatestVersion);
    }

    [Fact]
    public void VersionMetadataValidatesArtifactAndVersion()
    {
        const string releaseJson = """
            [
              {
                "tag_name": "v0.1.1alpha14",
                "draft": false,
                "published_at": "2026-12-28T00:00:00Z",
                "html_url": "https://github.com/xmsjx/MROToolkit/releases/tag/v0.1.1alpha14",
                "body": "notes",
                "assets": [
                  {
                    "name": "MRT-0.1.1alpha14-update.zip",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/v0.1.1alpha14/MRT-0.1.1alpha14-update.zip",
                    "size": 456
                  },
                  {
                    "name": "version.json",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/v0.1.1alpha14/version.json",
                    "size": 300
                  }
                ]
              }
            ]
            """;
        const string sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        const string metadataJson = """
            {
              "version": "0.1.1alpha14",
              "tag": "v0.1.1alpha14",
              "artifact": {
                "name": "MRT-0.1.1alpha14-update.zip",
                "size": 456,
                "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
              },
              "app": {
                "fileVersion": "0.1.1.18",
                "informationalVersion": "0.1.1alpha14"
              }
            }
            """;

        var info = UpdateChecker.ParseGitHubReleases(releaseJson, "0.1.1alpha13");

        Assert.NotNull(info);
        Assert.EndsWith("/version.json", info!.VersionMetadataUrl);
        var verified = UpdateChecker.ApplyVersionMetadata(info, metadataJson);
        Assert.NotNull(verified);
        Assert.True(verified!.UpdateAvailable);
        Assert.Equal("0.1.1alpha14", verified.LatestVersion);
        Assert.Equal(456, verified.Size);
        Assert.Equal(sha, verified.Sha256);

        var stableInfo = UpdateChecker.ParseGitHubReleases(releaseJson, "0.1.1");
        var stableVerified = UpdateChecker.ApplyVersionMetadata(stableInfo!, metadataJson);
        Assert.NotNull(stableVerified);
        Assert.False(stableVerified!.UpdateAvailable);
    }

    [Fact]
    public void VersionMetadataRejectsMismatchedArtifact()
    {
        const string releaseJson = """
            [
              {
                "tag_name": "0.1.1alpha14",
                "draft": false,
                "published_at": "2026-12-28T00:00:00Z",
                "html_url": "https://github.com/xmsjx/MROToolkit/releases/tag/0.1.1alpha14",
                "body": "notes",
                "assets": [
                  {
                    "name": "MRT-0.1.1alpha14-update.zip",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/0.1.1alpha14/MRT-0.1.1alpha14-update.zip",
                    "size": 456
                  },
                  {
                    "name": "version.json",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/0.1.1alpha14/version.json",
                    "size": 300
                  }
                ]
              }
            ]
            """;
        const string metadataJson = """
            {
              "version": "0.1.1alpha14",
              "tag": "v0.1.1alpha14",
              "artifact": {
                "name": "MRT-0.1.1alpha13-update.zip",
                "size": 456,
                "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
              },
              "app": {
                "informationalVersion": "0.1.1alpha14"
              }
            }
            """;

        var info = UpdateChecker.ParseGitHubReleases(releaseJson, "0.1.1alpha13");

        Assert.NotNull(info);
        Assert.Null(UpdateChecker.ApplyVersionMetadata(info!, metadataJson));
    }

    [Fact]
    public void DllPackageVersionMustMatchRelease()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "update-package-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string payloadPath = Path.Combine(root, "payload.txt");
            File.WriteAllText(payloadPath, "x", new UTF8Encoding(false));
            string payloadSha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(payloadPath))).ToLowerInvariant();
            string manifest = "{\"version\":\"0.1.1alpha14\",\"files\":[{\"path\":\"payload.txt\",\"sha256\":\""
                + payloadSha + "\",\"size\":1}]}";
            string zipPath = Path.Combine(root, "MRT-0.1.1alpha14-update.zip");
            using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "payload.txt", "x");
                WriteEntry(archive, "manifest.json", manifest);
            }

            Assert.True(UpdateInstaller.VerifyDllPackage(zipPath, out string reason, "0.1.1alpha14"), reason);
            Assert.False(UpdateInstaller.VerifyDllPackage(zipPath, out reason, "0.1.1alpha15"));
            Assert.Contains("版本", reason);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        using Stream stream = entry.Open();
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    [Fact]
    public void LegacyBetaReleaseIsNotTreatedAsMrtUpdate()
    {
        const string json = """
            [
              {
                "tag_name": "beta23.8.8",
                "draft": false,
                "published_at": "2026-12-27T06:31:18Z",
                "html_url": "https://github.com/xmsjx/L-Mechrevo-Next/releases/tag/beta23.8.8",
                "body": "legacy",
                "assets": [
                  {
                    "name": "MRT-0.1.0-setup.exe",
                    "browser_download_url": "https://github.com/xmsjx/L-Mechrevo-Next/releases/download/beta23.8.8/MRT-0.1.0-setup.exe",
                    "size": 123
                  }
                ]
              }
            ]
            """;

        Assert.Null(UpdateChecker.ParseGitHubReleases(json, "0.1.1alpha13"));
    }

    [Fact]
    public void NewerMrtReleaseIsOffered()
    {
        const string json = """
            [
              {
                "tag_name": "0.1.2",
                "draft": false,
                "published_at": "2026-12-28T00:00:00Z",
                "html_url": "https://github.com/xmsjx/MROToolkit/releases/tag/0.1.2",
                "body": "notes",
                "assets": [
                  {
                    "name": "MRT-0.1.2-update.zip",
                    "browser_download_url": "https://github.com/xmsjx/MROToolkit/releases/download/0.1.2/MRT-0.1.2-update.zip",
                    "size": 456
                  }
                ]
              }
            ]
            """;

        var info = UpdateChecker.ParseGitHubReleases(json, "0.1.1alpha13");

        Assert.NotNull(info);
        Assert.True(info!.UpdateAvailable);
        Assert.Equal("0.1.2", info.LatestVersion);
        Assert.Equal("MRT-0.1.2-update.zip", info.FileName);
    }

    [Fact]
    public void GitHubSourceFallsBackToMirror()
    {
        string[] candidates = UpdateChecker.BuildCheckCandidates(UpdateChecker.GitHubReleasesApi, preferMirror: false);

        Assert.Equal(UpdateChecker.GitHubReleasesApi, candidates[0]);
        Assert.Equal("https://gh-proxy.com/" + UpdateChecker.GitHubReleasesApi, candidates[1]);
    }

    [Fact]
    public void MirrorSourceIsPreferredWhenSelected()
    {
        string[] candidates = UpdateChecker.BuildCheckCandidates(UpdateChecker.GitHubReleasesApi, preferMirror: true);

        Assert.Equal("https://gh-proxy.com/" + UpdateChecker.GitHubReleasesApi, candidates[0]);
        Assert.Equal(UpdateChecker.GitHubReleasesApi, candidates[1]);
    }

    [Fact]
    public void ReleaseDownloadFallsBackToMirror()
    {
        Uri original = new("https://github.com/xmsjx/MROToolkit/releases/download/0.1.2/MRT-0.1.2-update.zip");

        Uri[] candidates = UpdateInstaller.BuildDownloadCandidates(original, preferMirror: false);

        Assert.Equal(original, candidates[0]);
        Assert.Equal(new Uri("https://gh-proxy.com/" + original.AbsoluteUri), candidates[1]);
    }

    [Fact]
    public void MirrorHostIsAllowedForDownloads()
    {
        Assert.True(UpdatePolicy.IsAllowedDownloadHost(new Uri("https://gh-proxy.com/")));
    }
}
