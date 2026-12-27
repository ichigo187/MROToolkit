using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace MROToolkit.Update;

internal static class UpdateChecker
{
	internal const string DefaultBaseUrl = "https://stats.l-mechrevo.cn";

	internal const string BetaChannel = "beta";

	internal static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(6L);

	internal static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(6);

	internal const long MaxPackageBytes = 419430400L;

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	private static UpdateInfo? cached;

	internal static Func<string, Task<string>>? HttpGetOverride { get; set; }

	internal static string? BaseUrlOverride { get; set; }

	internal static string BaseUrl => NormalizeBaseUrl(BaseUrlOverride ?? AppConfig.GetString("update_base_url") ?? "https://stats.l-mechrevo.cn");

	internal static bool AutoCheckEnabled => AppConfig.Get("check_updates", 1) != 0;

	internal static UpdateInfo? Cached => cached;
	internal static event Action<bool>? UpdateAvailabilityChanged;
	internal static bool HasAvailableUpdate => cached?.UpdateAvailable == true;

	internal static void ResetCache()
	{
		cached = null;
		AppConfig.Set("update_last_check", 0);
		AppConfig.Flush();
		UpdateAvailabilityChanged?.Invoke(false);
	}

	internal static bool ShouldAutoCheck(DateTime nowUtc, DateTime lastCheckUtc)
	{
		return nowUtc - lastCheckUtc >= AutoCheckInterval;
	}

	internal static bool ShouldAutoCheckNow(DateTime nowUtc)
	{
		return ShouldAutoCheck(nowUtc, DateTimeOffset.FromUnixTimeSeconds(AppConfig.Get("update_last_check", 0)).UtcDateTime);
	}

	internal static string BuildCheckUrl(string baseUrl, string version, string channel = "beta")
	{
		string value = NormalizeBaseUrl(baseUrl);
		return $"{value}/api/update_check.php?version={Uri.EscapeDataString(version)}&channel={Uri.EscapeDataString(channel)}";
	}

	internal const string RepositoryUrl = "https://github.com/xmsjx/MROToolkit";
	internal const string GhProxyPrefix = "https://gh-proxy.com/";
	internal const int UpdateSourceGitHub = 0;
	internal const int UpdateSourceMirror = 1;
	private const string UpdateSourcePreferenceKey = "update_source_mode";
	private const string LegacyPrimaryReleasesApi = "https://api.github.com/repos/LiangyuLu-lly/L-Mechrevo/releases";
	private const string LegacyForkReleasesApi = "https://api.github.com/repos/xmsjx/L-Mechrevo-Next/releases";
	internal const string GitHubReleasesApi = "https://api.github.com/repos/xmsjx/MROToolkit/releases?per_page=30";

	internal static bool PreferMirror =>
		AppConfig.Get(UpdateSourcePreferenceKey, UpdateSourceGitHub) == UpdateSourceMirror;

	internal static void SetPreferMirror(bool preferMirror)
	{
		AppConfig.Set(UpdateSourcePreferenceKey, preferMirror ? UpdateSourceMirror : UpdateSourceGitHub);
		AppConfig.Flush();
	}

	/// <summary>从 GitHub Releases 读取最新应用包（排除 GCU 服务包等非应用发布）。</summary>
	internal static async Task<UpdateInfo?> CheckSourcesAsync(bool force = false, string? versionOverride = null, bool? preferMirror = null)
	{
		EnsureSourceConfig();
		// 配置文件里指定了自定义服务器就只用它（界面不显示，改配置文件即可）。
		string? configuredBase = AppConfig.GetString("update_base_url");
		bool hasCustomServer = !string.IsNullOrWhiteSpace(configuredBase)
			&& !string.Equals(NormalizeBaseUrl(configuredBase), DefaultBaseUrl, StringComparison.OrdinalIgnoreCase);
		if (hasCustomServer)
		{
			UpdateInfo? customInfo = await CheckAsync(force, versionOverride).ConfigureAwait(false);
			if (customInfo == null) Logger.WriteLine("自定义更新服务器检查失败，未切换到其他更新源");
			if (customInfo != null) UpdateAvailabilityChanged?.Invoke(customInfo.UpdateAvailable);
			return customInfo;
		}
		UpdateInfo? primary = await CheckGitHubAsync(force, versionOverride, preferMirror).ConfigureAwait(false);
		if (primary != null) UpdateAvailabilityChanged?.Invoke(primary.UpdateAvailable);
		return primary;
	}

	internal static Task<UpdateInfo?> CheckGitHubAsync(bool force = false, string? versionOverride = null, bool? preferMirror = null)
		=> CheckGitHubReleasesAsync(PrimaryReleasesApi, "主源", force, versionOverride, useCache: true, preferMirror ?? PreferMirror);

	internal static string BuildMirrorUrl(string url) => GhProxyPrefix + url;

	internal static string[] BuildCheckCandidates(string apiUrl, bool preferMirror)
	{
		string mirror = BuildMirrorUrl(apiUrl);
		return preferMirror ? new[] { mirror, apiUrl } : new[] { apiUrl, mirror };
	}

	/// <summary>补齐默认更新源，并迁移旧的默认主源。</summary>
	private static void EnsureSourceConfig()
	{
		bool changed = false;
		string? primary = AppConfig.GetString("update_source_primary");
		if (string.IsNullOrWhiteSpace(primary) || IsLegacyPrimarySource(primary))
		{
			AppConfig.Set("update_source_primary", RepositoryUrl + "/releases");
			changed = true;
		}
		if (changed) AppConfig.Flush();
	}

	private static bool IsLegacyPrimarySource(string? configured)
	{
		string resolved = ResolveReleasesApi(configured, GitHubReleasesApi);
		string normalized = resolved.Split('?', 2)[0].TrimEnd('/');
		return string.Equals(normalized, LegacyPrimaryReleasesApi, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(normalized, LegacyForkReleasesApi, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>主源地址：配置文件可改，默认 MROToolkit Releases。</summary>
	internal static string PrimaryReleasesApi
	{
		get
		{
			string? configured = AppConfig.GetString("update_source_primary");
			return IsLegacyPrimarySource(configured) ? GitHubReleasesApi : ResolveReleasesApi(configured, GitHubReleasesApi);
		}
	}

	/// <summary>把配置文件里的仓库地址（或 API 地址）统一成 releases API。</summary>
	private static string ResolveReleasesApi(string? configured, string fallback)
	{
		if (string.IsNullOrWhiteSpace(configured)) return fallback;
		string value = configured.Trim().TrimEnd('/');
		if (value.Contains("api.github.com", StringComparison.OrdinalIgnoreCase))
		{
			return value.Contains('?', StringComparison.Ordinal) ? value : value + "?per_page=30";
		}
		int idx = value.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
		if (idx < 0) return fallback;
		string tail = value[(idx + "github.com/".Length)..].TrimEnd('/');
		if (tail.EndsWith("/releases", StringComparison.OrdinalIgnoreCase)) tail = tail[..^"/releases".Length];
		return tail.Length == 0 ? fallback : "https://api.github.com/repos/" + tail + "/releases?per_page=30";
	}

	private static async Task<UpdateInfo?> CheckGitHubReleasesAsync(string apiUrl, string source, bool force, string? versionOverride, bool useCache, bool preferMirror)
	{
		await Gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (useCache && !force && cached != null)
			{
				return cached;
			}
			if (useCache && !force && !ShouldAutoCheckNow(DateTime.UtcNow))
			{
				return cached;
			}
			string version = versionOverride ?? Program.ReleaseVersion;
			string? json = null;
			Exception? lastError = null;
			foreach (string candidateUrl in BuildCheckCandidates(apiUrl, preferMirror))
			{
				try
				{
					using HttpRequestMessage request = new(HttpMethod.Get, candidateUrl);
					request.Headers.UserAgent.ParseAdd("MROToolkit/" + Program.ReleaseLabel);
					request.Headers.Accept.ParseAdd("application/vnd.github+json");
					using HttpResponseMessage response = await UpdateHttp.Check.SendAsync(request).ConfigureAwait(continueOnCapturedContext: false);
					response.EnsureSuccessStatusCode();
					json = await response.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
					Logger.WriteLine(source + "更新检测线路：" + (candidateUrl.StartsWith(GhProxyPrefix, StringComparison.OrdinalIgnoreCase) ? "镜像站" : "GitHub 主站"));
					break;
				}
				catch (Exception ex)
				{
					lastError = ex;
					Logger.WriteLine(source + "更新检测线路失败：" + candidateUrl + " ⇒ " + ex.GetType().Name + " " + ex.Message);
				}
			}
			if (json == null)
			{
				Logger.WriteLine(source + "更新检测失败（静默跳过）：" + lastError?.GetType().Name + " " + lastError?.Message);
				return null;
			}
			UpdateInfo? info;
			try { info = ParseGitHubReleases(json, version); }
			catch (Exception ex)
			{
				Logger.WriteLine(source + "更新检测响应无法解析（静默跳过）：" + ex.GetType().Name);
				return null;
			}
			if (info == null)
			{
				Logger.WriteLine(source + "更新检测失败：没有可用的应用 Release");
				return null;
			}
			if (!string.IsNullOrWhiteSpace(info.VersionMetadataUrl))
			{
				string? metadataJson = await FetchVersionMetadataAsync(info.VersionMetadataUrl!, source, preferMirror).ConfigureAwait(continueOnCapturedContext: false);
				if (metadataJson == null)
				{
					Logger.WriteLine(source + "更新检测：version.json 读取失败，回退 Release 标签信息");
					if (!info.HasVerifiablePackage || !UpdatePolicy.IsAcceptablePackageSize(info.Size))
					{
						Logger.WriteLine(source + "更新检测：缺少可验证的更新包大小或 SHA-256，拒绝该 Release");
						return null;
					}
				}
				else
				{
					UpdateInfo? verified = ApplyVersionMetadata(info, metadataJson);
					if (verified == null)
					{
						Logger.WriteLine(source + "更新检测：version.json 校验失败，拒绝该 Release");
						return null;
					}
					info = verified;
				}
			}
			if (useCache)
			{
				cached = info;
				AppConfig.Set("update_last_check", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
			}
			Logger.WriteLine(source + $"更新检测：本机={info.CurrentVersion} 最新={info.LatestVersion ?? "(无)"} 有更新={info.UpdateAvailable} 资产={info.FileName ?? "(无)"}");
			return info;
		}
		finally
		{
			Gate.Release();
		}
	}

	private static async Task<string?> FetchVersionMetadataAsync(string url, string source, bool preferMirror)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
		{
			Logger.WriteLine(source + "更新检测：version.json 地址无效");
			return null;
		}
		foreach (Uri candidate in UpdateInstaller.BuildDownloadCandidates(uri, preferMirror))
		{
			if (!UpdatePolicy.IsAcceptableDownloadUri(candidate) || !UpdatePolicy.IsAllowedDownloadHost(candidate))
			{
				Logger.WriteLine(source + " version.json 线路被拒：" + candidate.AbsoluteUri);
				continue;
			}
			using CancellationTokenSource timeout = new CancellationTokenSource(UpdateChecker.HttpTimeout);
			try
			{
				using HttpResponseMessage response = await UpdateHttp.DownloadFollowingRedirectsAsync(candidate, timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
				response.EnsureSuccessStatusCode();
				long? contentLength = response.Content.Headers.ContentLength;
				if (contentLength.HasValue && contentLength.Value > 65536)
				{
					throw new InvalidDataException("version.json 超过 64 KiB");
				}
				await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
				using MemoryStream buffer = new MemoryStream();
				byte[] chunk = new byte[4096];
				int read;
				while ((read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), timeout.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0)
				{
					if (buffer.Length + read > 65536)
					{
						throw new InvalidDataException("version.json 超过 64 KiB");
					}
					buffer.Write(chunk, 0, read);
				}
				Logger.WriteLine(source + " version.json 线路：" + (candidate.Host.Equals("gh-proxy.com", StringComparison.OrdinalIgnoreCase) ? "镜像站" : candidate.Host));
				return Encoding.UTF8.GetString(buffer.ToArray());
			}
			catch (Exception ex)
			{
				Logger.WriteLine(source + " version.json 线路失败：" + candidate.Host + " ⇒ " + ex.GetType().Name + " " + ex.Message);
			}
		}
		return null;
	}

	/// <summary>取 -beta 后的发布版本号；以后主版本号可移除，不再依赖 0.293.x。</summary>
	private static string BetaVersion(string? version)
	{
		if (string.IsNullOrWhiteSpace(version)) return "";
		string text = version.Trim().TrimStart('v', 'V');
		int idx = text.IndexOf("-beta", StringComparison.OrdinalIgnoreCase);
		if (idx >= 0) return text[(idx + 5)..];
		// 以后 tag 可以只写 beta23.6.9，不再带 0.293.x 主版本。
		if (text.StartsWith("beta", StringComparison.OrdinalIgnoreCase)) return text[4..];
		return "";
	}

	private static bool IsNewerGitHub(string? candidate, string? current)
	{
		string candidateBeta = BetaVersion(candidate);
		string currentBeta = BetaVersion(current);
		// beta 包之间只看 beta 后面的版本，避免被 0.293.6.9 这类主版本号绑死。
		if (candidateBeta.Length > 0 && currentBeta.Length > 0)
		{
			return UpdateVersion.Compare(candidateBeta, currentBeta) > 0;
		}
		return UpdateVersion.Compare(candidate, current) > 0;
	}

	private static DateTime ReleasePublishedAt(JObject release)
	{
		string? text = Clean(release.Value<string>("published_at"))
			?? Clean(release.Value<string>("created_at"));
		return DateTime.TryParse(text, out DateTime value) ? value : DateTime.MinValue;
	}

	private static JObject? FindExternalGcuAsset(JArray releases)
	{
		foreach (JToken token in releases)
		{
			if (token is not JObject release) continue;
			if (release.Value<bool?>("draft") == true) continue;
			JArray? assets = release["assets"] as JArray;
			if (assets == null) continue;
			foreach (JToken assetToken in assets)
			{
				if (assetToken is not JObject asset) continue;
				string? name = Clean(asset.Value<string>("name"));
				if (name == null) continue;
				if (name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)
					&& name.Contains("gcu", StringComparison.OrdinalIgnoreCase))
				{
					return asset;
				}
			}
		}
		return null;
	}

	private static bool IsMrtUpdateAsset(string? name) =>
		name != null && name.StartsWith("MRT-", StringComparison.OrdinalIgnoreCase)
		&& name.Contains("update", StringComparison.OrdinalIgnoreCase)
		&& (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
			|| name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase));

	private static bool IsMrtSetupAsset(string? name) =>
		name != null && name.StartsWith("MRT-", StringComparison.OrdinalIgnoreCase)
		&& name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase);

	internal static UpdateInfo? ParseGitHubReleases(string? json, string currentVersion)
	{
		if (string.IsNullOrWhiteSpace(json)) return null;
		JArray releases;
		try { releases = JArray.Parse(json); }
		catch { return null; }
		JObject? newest = null;
		string newestVersion = "";
		DateTime newestPublished = DateTime.MinValue;
		foreach (JToken token in releases)
		{
			if (token is not JObject release) continue;
			if (release.Value<bool?>("draft") == true) continue;
			string? tag = Clean(release.Value<string>("tag_name"));
			if (string.IsNullOrWhiteSpace(tag)) continue;
			string normalized = tag!.TrimStart('v', 'V');
			if (!UpdatePolicy.IsSaneVersion(normalized)) continue;
			// 仅接受 MRT 的版本标签，忽略旧项目的 beta 迁移发布。
			if (normalized.StartsWith("beta", StringComparison.OrdinalIgnoreCase)) continue;
			JArray? assets = release["assets"] as JArray;
			// MRT 从 0.1.0 重新编号，只比较 MRT 应用包。
			bool hasUsableAsset = assets?.OfType<JObject>().Any(a =>
			{
				string? name = Clean(a.Value<string>("name"));
				return IsMrtUpdateAsset(name) || IsMrtSetupAsset(name);
			}) == true;
			if (!hasUsableAsset) continue;
			// 按发布时间取最新 Release，不再按版本号挑“最高版本”。
			DateTime published = ReleasePublishedAt(release);
			if (newest == null || published > newestPublished)
			{
				newest = release;
				newestVersion = normalized;
				newestPublished = published;
			}
		}
		if (newest == null) return null;
		string? chosenTag = Clean(newest.Value<string>("tag_name"));
		string latest = chosenTag?.TrimStart('v', 'V') ?? newestVersion;
		JArray? allAssets = newest["assets"] as JArray;
		JObject? updateAsset = allAssets?.OfType<JObject>()
			.FirstOrDefault(a => IsMrtUpdateAsset(Clean(a.Value<string>("name"))));
		JObject? setupAsset = allAssets?.OfType<JObject>()
			.FirstOrDefault(a => IsMrtSetupAsset(Clean(a.Value<string>("name"))));
		JObject? versionMetadataAsset = allAssets?.OfType<JObject>()
			.FirstOrDefault(a => string.Equals(Clean(a.Value<string>("name")), "version.json", StringComparison.OrdinalIgnoreCase));
		// 优先更新包；没有更新包才回退安装包。
		JObject? chosenAsset = updateAsset ?? setupAsset;
		string? setupName = Clean(setupAsset?.Value<string>("name"));
		string? setupUrl = Clean(setupAsset?.Value<string>("browser_download_url"));
		long? setupSize = setupAsset?.Value<long?>("size");
		string? setupSha = null;
		string? setupDigest = Clean(setupAsset?.Value<string>("digest"));
		if (setupDigest != null && setupDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
		{
			setupSha = setupDigest.Substring(7);
		}
		string? downloadUrl = Clean(chosenAsset?.Value<string>("browser_download_url"));
		string? digest = Clean(chosenAsset?.Value<string>("digest"));
		string? sha256 = null;
		if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
		{
			sha256 = digest.Substring(7);
		}
		long? size = chosenAsset?.Value<long?>("size");
		string? chosenName = Clean(chosenAsset?.Value<string>("name"));
		// 安装包只带安装器本身：外置 GCU 组件不再随更新走，避免多拉几十兆并拖垮更新流程。
		string? page = Clean(newest.Value<string>("html_url"));
		string? notes = Clean(newest.Value<string>("body"));
		string? date = Clean(newest.Value<string>("published_at"));
		bool available = IsNewerGitHub(latest, currentVersion);
		string? versionMetadataUrl = Clean(versionMetadataAsset?.Value<string>("browser_download_url"));
		return new UpdateInfo(currentVersion, latest, "github", false, available, date, notes,
			chosenName, size, sha256, downloadUrl, page, null,
			null, null, null, null,
			setupName, setupUrl, setupSize, setupSha, versionMetadataUrl);
	}

	internal static UpdateInfo? ApplyVersionMetadata(UpdateInfo info, string? json)
	{
		if (string.IsNullOrWhiteSpace(json)) return null;
		JObject metadata;
		try { metadata = JObject.Parse(json); }
		catch { return null; }

		string? version = Clean(metadata.Value<string>("version"));
		if (string.IsNullOrWhiteSpace(version)) return null;
		version = version!.Trim().TrimStart('v', 'V');
		if (!UpdatePolicy.IsSaneVersion(version)) return null;

		string? tag = Clean(metadata.Value<string>("tag"));
		if (!string.IsNullOrWhiteSpace(tag))
		{
			string normalizedTag = tag!.Trim().TrimStart('v', 'V');
			if (!UpdatePolicy.IsSaneVersion(normalizedTag) || UpdateVersion.Compare(normalizedTag, version) != 0)
			{
				return null;
			}
		}

		if (metadata["artifact"] is not JObject artifact) return null;
		string? artifactName = Clean(artifact.Value<string>("name"));
		long? artifactSize = artifact.Value<long?>("size");
		string? artifactSha = Clean(artifact.Value<string>("sha256"));
		if (string.IsNullOrWhiteSpace(artifactName)
			|| !UpdatePolicy.IsAcceptablePackageSize(artifactSize)
			|| !UpdatePolicy.IsValidSha256(artifactSha))
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(info.FileName)
			&& !string.Equals(info.FileName, artifactName, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (info.Size.HasValue && info.Size.Value != artifactSize!.Value) return null;
		if (!string.IsNullOrWhiteSpace(info.Sha256)
			&& !string.Equals(info.Sha256, artifactSha, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		if (metadata["app"] is JObject app)
		{
			string? appVersion = Clean(app.Value<string>("informationalVersion"));
			if (!string.IsNullOrWhiteSpace(appVersion) && UpdateVersion.Compare(appVersion, version) != 0)
			{
				return null;
			}
		}

		return info with
		{
			LatestVersion = version,
			UpdateAvailable = IsNewerGitHub(version, info.CurrentVersion),
			FileName = artifactName,
			Size = artifactSize,
			Sha256 = artifactSha
		};
	}

	internal static async Task<UpdateInfo?> CheckAsync(bool force = false, string? versionOverride = null)
	{
		await Gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (!force && (object)cached != null)
			{
				return cached;
			}
			if (!force && !ShouldAutoCheckNow(DateTime.UtcNow))
			{
				return cached;
			}
			string version = versionOverride ?? Program.ReleaseVersion;
			string text = BuildCheckUrl(BaseUrl, version);
			string json;
			try
			{
				string text2 = ((HttpGetOverride == null) ? (await GetCheckJsonAsync(text).ConfigureAwait(continueOnCapturedContext: false)) : (await HttpGetOverride(text).ConfigureAwait(continueOnCapturedContext: false)));
				json = text2;
			}
			catch (Exception ex)
			{
				Logger.WriteLine("更新检测失败（静默跳过）：" + ex.GetType().Name + " " + ex.Message);
				return null;
			}
			UpdateInfo updateInfo = ParseResponse(json);
			if ((object)updateInfo == null)
			{
				Logger.WriteLine("更新检测失败（静默跳过）：响应无法解析");
				return null;
			}
			updateInfo = updateInfo with
			{
				CurrentVersion = version
			};
			if (updateInfo.UpdateAvailable && !UpdateVersion.IsNewer(updateInfo.LatestVersion, updateInfo.CurrentVersion))
			{
				Logger.WriteLine($"更新检测：服务端报有更新，但 {updateInfo.LatestVersion} 并不比本机 {updateInfo.CurrentVersion} 新，按无更新处理");
				updateInfo = updateInfo with
				{
					UpdateAvailable = false
				};
			}
			cached = updateInfo;
			AppConfig.Set("update_last_check", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
			Logger.WriteLine($"更新检测：本机={updateInfo.CurrentVersion} 服务端={updateInfo.LatestVersion ?? "(无)"} (服务端上报 current_version={updateInfo.ServerCurrentVersion ?? "(无)"}) 有更新={updateInfo.UpdateAvailable} 通道={updateInfo.Channel}{(updateInfo.ChannelFallback ? "(回退)" : "")}");
			return updateInfo;
		}
		finally
		{
			Gate.Release();
		}
	}

	private static async Task<string> GetCheckJsonAsync(string url)
	{
		using HttpResponseMessage response = await UpdateHttp.Check.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(continueOnCapturedContext: false);
		if (UpdateHttp.IsRedirect(response.StatusCode))
		{
			throw new HttpRequestException(UpdateHttp.RedirectRefusedReason(response.StatusCode));
		}
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
	}

	internal static string NormalizeBaseUrl(string? raw)
	{
		string text = (raw ?? "").Trim().TrimEnd('/');
		if (text.Length == 0)
		{
			return "https://stats.l-mechrevo.cn";
		}
		if (Uri.TryCreate(text, UriKind.Absolute, out Uri result) && (result.Scheme == Uri.UriSchemeHttps || (result.Scheme == Uri.UriSchemeHttp && result.IsLoopback)))
		{
			return text;
		}
		Logger.WriteLine("更新基址不合法（" + ((text.Length == 0) ? "(空)" : text) + "），已回退到默认基址 https://stats.l-mechrevo.cn");
		return "https://stats.l-mechrevo.cn";
	}

	internal static UpdateInfo? ParseResponse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		JObject jObject;
		try
		{
			jObject = JObject.Parse(json);
		}
		catch
		{
			return null;
		}
		JToken? jToken = jObject["ok"];
		if (jToken != null && jToken.Type == JTokenType.Boolean && !jObject.Value<bool>("ok"))
		{
			return null;
		}
		if (!(jObject["data"] is JObject jObject2))
		{
			return null;
		}
		string text = Clean(jObject2.Value<string>("current_version"));
		string text2 = Clean(jObject2.Value<string>("latest_version"));
		if (text2 != null && !UpdatePolicy.IsSaneVersion(text2))
		{
			Logger.WriteLine("更新检测：服务端 latest_version 不合法（" + text2 + "），拒绝该响应");
			return null;
		}
		string text3 = Clean(jObject2.Value<string>("download_url"));
		if (text3 != null && (!Uri.TryCreate(text3, UriKind.Absolute, out Uri result) || !UpdatePolicy.IsAcceptableDownloadUri(result)))
		{
			Logger.WriteLine("更新检测：download_url 不是 HTTPS 地址（" + text3 + "），拒绝该响应");
			return null;
		}
		bool updateAvailable = jObject2.Value<bool?>("update_available") == true;
		if (text2 == null)
		{
			updateAvailable = false;
		}
		long? size = jObject2.Value<long?>("size");
		if (size.HasValue)
		{
			long valueOrDefault = size.GetValueOrDefault();
			if (!UpdatePolicy.IsAcceptablePackageSize(valueOrDefault))
			{
				Logger.WriteLine($"更新检测：size 不在允许范围（{valueOrDefault}），拒绝该响应");
				return null;
			}
		}
		return new UpdateInfo(text ?? "", text2, Clean(jObject2.Value<string>("channel")) ?? "", jObject2.Value<bool?>("channel_fallback") == true, updateAvailable, Clean(jObject2.Value<string>("release_date")), Clean(jObject2.Value<string>("notes")), Clean(jObject2.Value<string>("filename")), size, Clean(jObject2.Value<string>("sha256")), text3, Clean(jObject2.Value<string>("download_page")), text);
	}

	private static string? Clean(string? value)
	{
		if (!string.IsNullOrWhiteSpace(value))
		{
			return value.Trim();
		}
		return null;
	}
}
