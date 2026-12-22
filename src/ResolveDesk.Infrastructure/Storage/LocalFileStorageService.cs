using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Infrastructure.Storage;

public sealed class LocalFileStorageService : IFileStorageService
{
    private const int BufferSize = 81920;

    private readonly string _rootPath;
    private readonly string _rootPathWithSeparator;

    public LocalFileStorageService(
        IOptions<FileStorageOptions> options,
        IHostEnvironment hostEnvironment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hostEnvironment);

        var configuredRoot = string.IsNullOrWhiteSpace(options.Value.RootPath)
            ? "storage/attachments"
            : options.Value.RootPath.Trim();

        var resolvedRoot = Path.IsPathRooted(configuredRoot)
            ? Path.GetFullPath(configuredRoot)
            : Path.GetFullPath(Path.Combine(hostEnvironment.ContentRootPath, configuredRoot));

        _rootPath = resolvedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _rootPathWithSeparator = _rootPath + Path.DirectorySeparatorChar;
    }

    public async Task<string> SaveAsync(
        Guid ticketId,
        string safeExtension,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        if (ticketId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del ticket no puede estar vacío.", nameof(ticketId));
        }

        ArgumentNullException.ThrowIfNull(content);

        var normalizedExtension = ValidateSafeExtension(safeExtension);
        var relativePath = $"{ticketId:N}/{Guid.NewGuid():N}{normalizedExtension}";
        var fullPath = ResolveContainedFullPath(relativePath);

        var targetDirectory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("No se pudo determinar el directorio destino del archivo.");

        Directory.CreateDirectory(targetDirectory);

        try
        {
            await using var fileStream = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous);

            await content.CopyToAsync(fileStream, BufferSize, cancellationToken);
            await fileStream.FlushAsync(cancellationToken);

            return relativePath;
        }
        catch
        {
            TryDeletePartialFile(fullPath);
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(
        string storagePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = ResolveContainedFullPath(storagePath);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteIfExistsAsync(
        string storagePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = ResolveContainedFullPath(storagePath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string ResolveContainedFullPath(string storagePath)
    {
        if (string.IsNullOrWhiteSpace(storagePath) || storagePath.Contains('\0'))
        {
            throw new InvalidOperationException("La ruta de almacenamiento del archivo adjunto no es válida.");
        }

        if (Path.IsPathRooted(storagePath) || storagePath.StartsWith('/') || storagePath.StartsWith('\\'))
        {
            throw new InvalidOperationException("La ruta de almacenamiento del archivo adjunto debe ser relativa.");
        }

        var normalizedRelative = storagePath
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);

        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, normalizedRelative));

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!fullPath.StartsWith(_rootPathWithSeparator, comparison))
        {
            throw new InvalidOperationException(
                "Intento de acceso fuera del directorio raíz de almacenamiento de archivos.");
        }

        return fullPath;
    }

    private static string ValidateSafeExtension(string safeExtension)
    {
        if (string.IsNullOrWhiteSpace(safeExtension)
            || safeExtension.Length < 2
            || safeExtension[0] != '.')
        {
            throw new ArgumentException("La extensión del archivo adjunto no es válida.", nameof(safeExtension));
        }

        for (var i = 1; i < safeExtension.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(safeExtension[i]))
            {
                throw new ArgumentException("La extensión del archivo adjunto contiene caracteres no permitidos.", nameof(safeExtension));
            }
        }

        return safeExtension.ToLowerInvariant();
    }

    private static void TryDeletePartialFile(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch
        {
            // Best-effort cleanup of partially written file before rethrowing original exception.
        }
    }
}
