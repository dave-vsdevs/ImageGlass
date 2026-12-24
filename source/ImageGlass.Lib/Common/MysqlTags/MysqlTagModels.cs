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

namespace ImageGlass.Common.MysqlTags;


/// <summary>
/// One tag and how many photos carry it.
/// </summary>
public sealed record MysqlTagCount(string Tag, int PhotoCount)
{
    public string DisplayText => $"{Tag}  ({PhotoCount})";
}


/// <summary>
/// One photo row mapped from the tagging database.
/// </summary>
public sealed record MysqlTaggedFile(string Prefix, string File, DateTime? CaptureTime);


/// <summary>
/// Result of probing optional Ollama tables.
/// </summary>
public sealed record MysqlTagSchemaInfo(bool HasTags, bool HasOllamaTags, bool HasOllamaCaptions);


/// <summary>
/// Photo query result, including the uncapped match count.
/// </summary>
public sealed record MysqlTagPhotoQueryResult(
    IReadOnlyList<MysqlTaggedFile> Files,
    int TotalCount,
    int Limit);


/// <summary>
/// Tags and captions for the photo currently shown in the viewer.
/// </summary>
public sealed record MysqlCurrentPhotoTags(
    IReadOnlyList<string> VisionTags,
    IReadOnlyList<MysqlOllamaTag> OllamaTags,
    IReadOnlyList<MysqlOllamaCaption> Captions,
    bool FoundInDatabase);


/// <summary>
/// One Ollama tag, labeled with its model.
/// </summary>
public sealed record MysqlOllamaTag(string Tag, string Model);


/// <summary>
/// One Ollama caption, labeled with its model.
/// </summary>
public sealed record MysqlOllamaCaption(string Caption, string Model);
