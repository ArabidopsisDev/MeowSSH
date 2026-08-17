using System.Text;

namespace MeowSSH.Core.Terminal;

/// <summary>
/// Preserves a text decoder across SSH output chunks before feeding the incremental
/// terminal parser. This is important when a multi-byte character is split between
/// ShellStream reads.
/// </summary>
public sealed class TerminalByteDecoder
{
    private const int CharacterBufferSize = 1024;

    private readonly object _gate = new();
    private readonly Decoder _decoder;
    private readonly TerminalBuffer _terminal;

    public TerminalByteDecoder(TerminalBuffer terminal, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        ArgumentNullException.ThrowIfNull(encoding);

        _terminal = terminal;
        _decoder = encoding.GetDecoder();
    }

    public void Write(ReadOnlyMemory<byte> bytes) => Write(bytes.Span);

    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return;
        }

        lock (_gate)
        {
            Span<char> characters = stackalloc char[CharacterBufferSize];

            while (!bytes.IsEmpty)
            {
                _decoder.Convert(
                    bytes,
                    characters,
                    flush: false,
                    out var bytesUsed,
                    out var charactersUsed,
                    out _);

                if (charactersUsed > 0)
                {
                    _terminal.Write(characters[..charactersUsed]);
                }

                bytes = bytes[bytesUsed..];
                if (bytesUsed == 0 && charactersUsed == 0)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Emits any buffered partial character according to the encoding fallback policy.
    /// Call this once when the SSH output stream ends.
    /// </summary>
    public void Flush()
    {
        lock (_gate)
        {
            Span<char> characters = stackalloc char[CharacterBufferSize];
            var completed = false;

            while (!completed)
            {
                _decoder.Convert(
                    ReadOnlySpan<byte>.Empty,
                    characters,
                    flush: true,
                    out _,
                    out var charactersUsed,
                    out completed);

                if (charactersUsed > 0)
                {
                    _terminal.Write(characters[..charactersUsed]);
                }
            }
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _decoder.Reset();
        }
    }
}
