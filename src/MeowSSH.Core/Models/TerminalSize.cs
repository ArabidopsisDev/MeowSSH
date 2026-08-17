namespace MeowSSH.Core.Models;

public readonly record struct TerminalSize(
    int Columns,
    int Rows,
    int PixelWidth = 0,
    int PixelHeight = 0);
