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
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageGlass.Common.Types;
using ImageGlass.Tools;

namespace ImageGlass.Common.MysqlTags;


[JsonSerializable(typeof(MysqlTagPanelConfig))]
public partial class MysqlTagPanelConfigJsonContext : JsonSerializerContext { }


/// <summary>
/// Connection and path-mapping settings for the MySQL tag panel.
/// Persisted in <see cref="Config.ToolSettings"/> under <see cref="TOOL_ID"/>.
/// </summary>
public class MysqlTagPanelConfig() : PhReactive
{
    public const string TOOL_ID = "Tool_MysqlTagPanel";


    public string Host
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = "vsdb.vsdevs.com";


    public uint Port
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = 3306;


    public string Database
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = "vision_2022";


    public string User
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = string.Empty;


    public string Password
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = string.Empty;


    public string SharePrefix
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = "Photos";


    public string MountRoot
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = @"P:\";


    public double MinScore
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = 0.7;


    public int QueryLimit
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = 5000;


    public int Version
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = 0;


    public MysqlTagSource Source
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = MysqlTagSource.GoogleVision;


    public MysqlTagMatchMode MatchMode
    {
        get; set
        {
            if (field == value) return;
            field = value;
            _ = OnPropertyChanged();
        }
    } = MysqlTagMatchMode.All;


    /// <summary>
    /// Loads settings from <see cref="Config.ToolSettings"/>.
    /// </summary>
    public static MysqlTagPanelConfig Load()
    {
        if (Core.Config.ToolSettings.TryGetValue(TOOL_ID, out var jsonEl))
        {
            var loaded = jsonEl.Deserialize(MysqlTagPanelConfigJsonContext.Default.MysqlTagPanelConfig);
            if (loaded is not null) return loaded;
        }

        return new MysqlTagPanelConfig();
    }


    /// <summary>
    /// Saves settings to <see cref="Config.ToolSettings"/>.
    /// </summary>
    public void Save()
    {
        var jsonEl = JsonSerializer.SerializeToElement(this, MysqlTagPanelConfigJsonContext.Default.MysqlTagPanelConfig);
        ToolRegistry.SetToolSettings(TOOL_ID, jsonEl);
    }


    /// <summary>
    /// Copies editable fields from another instance.
    /// </summary>
    public void CopyFrom(MysqlTagPanelConfig other)
    {
        Host = other.Host;
        Port = other.Port;
        Database = other.Database;
        User = other.User;
        Password = other.Password;
        SharePrefix = other.SharePrefix;
        MountRoot = other.MountRoot;
        MinScore = other.MinScore;
        QueryLimit = other.QueryLimit;
        Version = other.Version;
        Source = other.Source;
        MatchMode = other.MatchMode;
    }
}
