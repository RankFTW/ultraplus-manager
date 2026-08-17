namespace UltraPlusManager.Linux.Services;

/// <summary>
/// Resolves symlinks so file operations land on the real target rather than a link.
/// Ported from the Windows app's IPathResolutionService/PathResolutionService - this Linux
/// port had nothing filling this role, so install_root_only games (Cyberpunk 2077) had their
/// mod files extracted relative to game.Path completely unresolved. That's a real gap on
/// Linux specifically: game libraries here are commonly reached through mount points or
/// symlinks (e.g. a Steam library on a separate drive), which Windows's junction/symlink
/// resolution was already built to handle.
/// </summary>
public interface IPathResolutionService
{
    /// <summary>
    /// Resolves a path, following symlinks to the final target.
    /// Returns the resolved path, or the original path if it isn't a link, or null if
    /// resolution fails (e.g. a broken link).
    /// </summary>
    string? ResolvePath(string path);
}
