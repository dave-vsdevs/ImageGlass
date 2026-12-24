/*
ImageGlass - A Fast, Seamless Photo Viewer
Copyright (C) 2010 - 2027 DUONG DIEU PHAP
Project homepage: https://imageglass.org

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ImageGlass.Common.MysqlTags;


/// <summary>
/// Maps tagging-database paths to local files and back.
/// The configured share prefix (default <c>Photos</c>) is the mount itself:
/// <c>P:\</c> + <c>Camera/a.jpg</c> = <c>P:\Camera\a.jpg</c>.
/// </summary>
public static class MysqlTagPathMapper
{
    /// <summary>
    /// Builds a local path from a database prefix and relative file path.
    /// </summary>
    public static string ToLocalPath(string mountRoot, string sharePrefix, string dbPrefix, string dbFile)
    {
        var relative = (dbFile ?? string.Empty)
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar)
            .TrimStart(Path.DirectorySeparatorChar);

        if (string.Equals(dbPrefix, sharePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(NormalizeRoot(mountRoot), relative);
        }

        return Path.Combine(NormalizeRoot(mountRoot), dbPrefix ?? string.Empty, relative);
    }


    /// <summary>
    /// Converts a local photo path to the database relative path (<c>/</c> separators, no leading slash).
    /// </summary>
    public static bool TryGetRelativePath(string localPath, string mountRoot, out string relativePath)
    {
        relativePath = string.Empty;
        if (string.IsNullOrWhiteSpace(localPath) || string.IsNullOrWhiteSpace(mountRoot)) return false;

        var comparison = OperatingSystem.IsLinux()
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        var root = NormalizeRoot(mountRoot).TrimEnd(Path.DirectorySeparatorChar);
        var full = localPath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);

        if (!full.StartsWith(root, comparison)) return false;
        if (full.Length > root.Length && full[root.Length] != Path.DirectorySeparatorChar) return false;

        var rest = full[root.Length..].TrimStart(Path.DirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(rest)) return false;

        relativePath = rest.Replace(Path.DirectorySeparatorChar, '/');
        return true;
    }


    /// <summary>
    /// Lowercase 32-char hex MD5 of the UTF-8 relative path, matching <c>files.file_name_hash</c>.
    /// </summary>
    public static string ComputeFileNameHash(string relativePath)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(relativePath));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }


    private static string NormalizeRoot(string mountRoot)
    {
        var root = mountRoot.Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar)
            .TrimEnd(Path.DirectorySeparatorChar);
        if (root.Length == 2 && root[1] == ':') root += Path.DirectorySeparatorChar;
        return root;
    }
}
