using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowSSH.Infrastructure.Persistence;

public abstract class JsonFileStore<TDocument>
    where TDocument : class, new()
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _path;

    protected JsonFileStore(string path)
    {
        _path = path;
    }

    protected async Task<TResult> ReadAsync<TResult>(
        Func<TDocument, TResult> read,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadUnsafeAsync(cancellationToken).ConfigureAwait(false);
            return read(document);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected async Task<TResult> UpdateAsync<TResult>(
        Func<TDocument, TResult> update,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = await LoadUnsafeAsync(cancellationToken).ConfigureAwait(false);
            var result = update(document);
            await SaveUnsafeAsync(document, cancellationToken).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TDocument> LoadUnsafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return new TDocument();
        }

        await using var stream = File.OpenRead(_path);
        return await JsonSerializer.DeserializeAsync<TDocument>(
                   stream,
                   SerializerOptions,
                   cancellationToken)
               .ConfigureAwait(false)
               ?? new TDocument();
    }

    private async Task SaveUnsafeAsync(TDocument document, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("The persistence path has no directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = _path + ".tmp";
        await using (var stream = new FileStream(
                         temporaryPath,
                         FileMode.Create,
                         FileAccess.Write,
                         FileShare.None,
                         16 * 1024,
                         FileOptions.Asynchronous | FileOptions.WriteThrough))
        {
            await JsonSerializer.SerializeAsync(
                    stream,
                    document,
                    SerializerOptions,
                    cancellationToken)
                .ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporaryPath, _path, overwrite: true);
    }
}
