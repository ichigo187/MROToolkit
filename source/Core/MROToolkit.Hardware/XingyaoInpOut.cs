using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace MROToolkit.Hardware;

internal sealed class XingyaoInpOut
{
	private const string PackageUrl = "https://dvps.highrez.co.uk/downloads/InpOut32/InpOutBinaries_1501.zip";
	private const string PackageSha256 = "7B56D19F0B18E5432A6564A5928CE53439DD5A632BCEC1BB52A117BE640B533F";
	private const string LibrarySha256 = "5F27ED4D5CD58A1EE23DEEB802E09E73F3A1D884CE2135F6E827F67B171269E7";
	private const string LibraryName = "inpoutx64.dll";
	private const string LicenseName = "license.txt";

	private static readonly object Gate = new object();
	private static readonly SemaphoreSlim CacheGate = new(1, 1);
	private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
	{
		Timeout = TimeSpan.FromSeconds(25),
		MaxResponseContentBufferSize = 256 * 1024
	};

	private static XingyaoInpOut? _instance;

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate short Inp32(short port);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate void Out32(short port, short value);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate int IsInpOutDriverOpen();

	private readonly Inp32 _read;
	private readonly Out32 _write;

	private XingyaoInpOut(nint library)
	{
		_read = Marshal.GetDelegateForFunctionPointer<Inp32>(NativeLibrary.GetExport(library, "Inp32"));
		_write = Marshal.GetDelegateForFunctionPointer<Out32>(NativeLibrary.GetExport(library, "Out32"));
		var isOpen = Marshal.GetDelegateForFunctionPointer<IsInpOutDriverOpen>(
			NativeLibrary.GetExport(library, "IsInpOutDriverOpen"));
		if (isOpen() == 0)
			throw new InvalidOperationException("Windows 未能加载 InpOutx64 驱动");
	}

	internal byte Read(short port) => unchecked((byte)_read(port));

	internal void Write(short port, byte value) => _write(port, value);

	internal static XingyaoInpOut GetOrLoad(bool downloadIfMissing)
	{
		if (downloadIfMissing)
			PrepareAsync(CancellationToken.None).GetAwaiter().GetResult();
		lock (Gate)
		{
			if (_instance != null)
				return _instance;
			if (RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
				throw new PlatformNotSupportedException("InpOutx64 需要 x64 进程");

			string directory = Path.Combine(AppContext.BaseDirectory, "Components", "InpOut-1.5.0.1");
			string path = Path.Combine(directory, LibraryName);
			ImportLegacyCache(path, directory);
			using FileStream library = OpenCachedLibrary(path)
				?? throw new FileNotFoundException("InpOutx64 组件尚未下载或校验失败");
			nint handle = NativeLibrary.Load(path, typeof(XingyaoInpOut).Assembly, DllImportSearchPath.System32);
			try
			{
				_instance = new XingyaoInpOut(handle);
				return _instance;
			}
			catch
			{
				NativeLibrary.Free(handle);
				throw;
			}
		}
	}

	private static void ImportLegacyCache(string path, string directory)
	{
		using (FileStream? current = OpenCachedLibrary(path))
			if (current != null) return;
		string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		if (string.IsNullOrEmpty(programFiles)) return;
		string legacyDirectory = Path.Combine(programFiles, "L-Mechrevo", "Components", "InpOut-1.5.0.1");
		using FileStream? cached = OpenCachedLibrary(Path.Combine(legacyDirectory, LibraryName));
		if (cached == null) return;
		Directory.CreateDirectory(directory);
		string stagedPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
		try
		{
			using (var destination = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				cached.CopyTo(destination);
			string license = Path.Combine(legacyDirectory, LicenseName);
			if (File.Exists(license)) File.Copy(license, Path.Combine(directory, LicenseName), overwrite: true);
			try { File.Move(stagedPath, path, overwrite: true); }
			catch (IOException)
			{
				using FileStream winner = OpenCachedLibrary(path)
					?? throw new InvalidDataException("InpOutx64 缓存迁移失败");
			}
		}
		finally { File.Delete(stagedPath); }
	}

	internal static async Task PrepareAsync(CancellationToken cancellationToken)
	{
		await CacheGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			string directory = Path.Combine(AppContext.BaseDirectory, "Components", "InpOut-1.5.0.1");
			string path = Path.Combine(directory, LibraryName);
			ImportLegacyCache(path, directory);
			using (FileStream? library = OpenCachedLibrary(path))
				if (library != null) return;
			byte[] package = await Client.GetByteArrayAsync(PackageUrl, cancellationToken).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			CachePackage(package, path, directory);
		}
		finally { CacheGate.Release(); }
	}

	internal static void CachePackage(byte[] package, string path, string directory)
	{
		if (Convert.ToHexString(SHA256.HashData(package)) != PackageSha256)
			throw new InvalidDataException("InpOutx64 下载包 SHA-256 校验失败");

		using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
		var libraryEntry = zip.GetEntry("x64/" + LibraryName)
			?? throw new InvalidDataException("InpOutx64 下载包缺少 x64 DLL");
		var licenseEntry = zip.GetEntry(LicenseName)
			?? throw new InvalidDataException("InpOutx64 下载包缺少许可证");
		Directory.CreateDirectory(directory);
		string stagedPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
		try
		{
			libraryEntry.ExtractToFile(stagedPath);
			using (OpenCachedLibrary(stagedPath)
				?? throw new InvalidDataException("InpOutx64 DLL SHA-256 校验失败"))
			{
			}
			licenseEntry.ExtractToFile(Path.Combine(directory, LicenseName), overwrite: true);
			try { File.Move(stagedPath, path, overwrite: true); }
			catch (IOException)
			{
				using FileStream winner = OpenCachedLibrary(path)
					?? throw new InvalidDataException("InpOutx64 缓存写入失败");
			}
		}
		finally
		{
			File.Delete(stagedPath);
		}
	}

	private static FileStream? OpenCachedLibrary(string path)
	{
		if (!File.Exists(path))
			return null;
		var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		try
		{
			if (stream.Length == 98304 && Convert.ToHexString(SHA256.HashData(stream)) == LibrarySha256)
			{
				stream.Position = 0;
				return stream;
			}
		}
		catch
		{
			stream.Dispose();
			throw;
		}
		stream.Dispose();
		return null;
	}
}
