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
using System.Collections.Generic;
using System.IO;
using ImageGlass.Common.Types;

namespace ImageGlass.Common.Photoing;

public partial class PhotoManager
{
    /// <summary>
    /// Enables or disables explicit-playlist mode.
    /// </summary>
    public void SetPlaylistMode(bool enabled)
    {
        _isPlaylistMode.Set(enabled);
    }


    /// <summary>
    /// Replaces the photo list with <paramref name="filePaths"/> in the given order.
    /// Missing files are skipped and counted in <paramref name="missingCount"/>.
    /// </summary>
    public Photo? LoadExplicitFileList(IReadOnlyList<string> filePaths, string? currentFilePath, out int missingCount)
    {
        Core.FileSearchProvider?.CancelSearching();
        StopFileWatcher();
        SetPlaylistMode(true);

        var preservedPhoto = Current;
        Clear(excludeFromDisposal: preservedPhoto);

        var existing = new List<string>(filePaths.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        missingCount = 0;

        foreach (var rawPath in filePaths)
        {
            var path = BHelper.ResolvePath(rawPath);
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path)) continue;

            if (BHelper.CheckPath(path) != PathType.File)
            {
                missingCount++;
                continue;
            }

            existing.Add(path);
        }

        DistinctDirs = CollectDistinctDirs(existing);

        if (existing.Count == 0)
        {
            if (preservedPhoto is not null) preservedPhoto.Dispose();
            InitPhoto = null;
            return null;
        }

        Add(existing);

        var resolvedCurrent = BHelper.ResolvePath(currentFilePath);
        var initPath = existing[0];
        if (!string.IsNullOrWhiteSpace(resolvedCurrent) && IndexOf(resolvedCurrent) >= 0)
        {
            initPath = resolvedCurrent;
        }

        if (preservedPhoto is not null
            && string.Equals(preservedPhoto.FilePath, initPath, StringComparison.OrdinalIgnoreCase))
        {
            InitPhoto = preservedPhoto;
        }
        else
        {
            preservedPhoto?.Dispose();
            InitPhoto = Get(initPath) ?? new Photo(initPath);
        }

        _ = Select(initPath);
        return InitPhoto;
    }


    private static List<string> CollectDistinctDirs(List<string> filePaths)
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in filePaths)
        {
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(dir) || !seen.Add(dir)) continue;
            dirs.Add(dir);
        }

        return dirs;
    }
}
