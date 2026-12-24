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
using System.Text.Json.Serialization;
using ImageGlass.Common.Types.JsonTypeConverters;

namespace ImageGlass.Common.MysqlTags;


/// <summary>
/// Tag source selected in the MySQL tag panel.
/// </summary>
[JsonConverter(typeof(JsonStringEnumSafeConverter<MysqlTagSource>))]
public enum MysqlTagSource
{
    GoogleVision,
    Ollama,
    Both,
}


/// <summary>
/// How multiple selected tags are combined.
/// </summary>
[JsonConverter(typeof(JsonStringEnumSafeConverter<MysqlTagMatchMode>))]
public enum MysqlTagMatchMode
{
    All,
    Any,
}
