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
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ImageGlass.Common;
using ImageGlass.Common.Localization;
using ImageGlass.Common.MysqlTags;
using ImageGlass.Common.Photoing;
using ImageGlass.Common.ServiceProviders;
using ImageGlass.UI;
using ImageGlass.UI.Viewer;
using ImageGlass.UI.Windowing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ImageGlass.Tools;

public partial class MysqlTagPanelControl : PhControl
{
    private MysqlTagPanelConfig _config = new();
    private MysqlTagSchemaInfo _schema = new(false, false, false);
    private readonly List<MysqlTagCount> _allTags = [];
    private CancellationTokenSource? _queryCts;
    private CancellationTokenSource? _photoCts;
    private bool _uiReady;
    private bool _suppressUiEvents;


    public MysqlTagPanelControl()
    {
        InitializeComponent();
    }


    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_uiReady) return;
        _uiReady = true;

        _config = MysqlTagPanelConfig.Load();
        WireEvents();
        ApplyConfigToUi();
        LocalizeUi();

        var viewer = GetViewer();
        if (viewer is not null) viewer.PhotoLoading += Viewer_PhotoLoading;

        _ = RefreshAsync();
        _ = RefreshCurrentPhotoAsync();
    }


    protected override void OnUnloaded(RoutedEventArgs e)
    {
        var viewer = GetViewer();
        if (viewer is not null) viewer.PhotoLoading -= Viewer_PhotoLoading;

        Cancel(ref _queryCts);
        Cancel(ref _photoCts);
        _config.Save();
        base.OnUnloaded(e);
    }


    protected override void OnIgLanguageChanged()
    {
        base.OnIgLanguageChanged();
        LocalizeUi();
    }


    private void WireEvents()
    {
        PART_BtnSettings.Click += async (_, _) => await ShowSettingsAsync();
        PART_BtnClose.Click += async (_, _) =>
        {
            if (Core.API is not null)
            {
                _ = await Core.API.RunApiAsync(API.IG_ToggleTagPanel, "false");
            }
        };
        PART_BtnApply.Click += async (_, _) => await ApplySelectedTagsAsync();
        PART_BtnRefresh.Click += async (_, _) => await RefreshAsync();
        PART_Search.TextChanged += (_, _) => ApplyTagFilter();
        PART_CmbSource.SelectionChanged += async (_, _) =>
        {
            if (_suppressUiEvents) return;
            _config.Source = ReadSource();
            _config.Save();
            await RefreshAsync();
        };
        PART_RadAll.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || PART_RadAll.IsChecked != true) return;
            _config.MatchMode = MysqlTagMatchMode.All;
            _config.Save();
        };
        PART_RadAny.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || PART_RadAny.IsChecked != true) return;
            _config.MatchMode = MysqlTagMatchMode.Any;
            _config.Save();
        };
        PART_NumMinScore.ValueChanged += async (_, _) =>
        {
            if (_suppressUiEvents) return;
            _config.MinScore = (double)(PART_NumMinScore.Value ?? 0);
            _config.Save();
            await RefreshAsync();
        };
    }


    private void ApplyConfigToUi()
    {
        _suppressUiEvents = true;
        PART_CmbSource.SelectedIndex = (int)_config.Source;
        PART_RadAll.IsChecked = _config.MatchMode == MysqlTagMatchMode.All;
        PART_RadAny.IsChecked = _config.MatchMode == MysqlTagMatchMode.Any;
        PART_NumMinScore.Value = (decimal)_config.MinScore;
        PART_NumMinScore.IsEnabled = _config.Source != MysqlTagSource.Ollama;
        _suppressUiEvents = false;
    }


    private void LocalizeUi()
    {
        ToolTip.SetTip(PART_BtnSettings, Core.Lang[LangId.TagPanel_Settings]);
        ToolTip.SetTip(PART_BtnClose, Core.Lang[LangId._Close]);
        PART_BtnApply.Text = Core.Lang[LangId.TagPanel_Apply];
        PART_BtnRefresh.Text = Core.Lang[LangId.TagPanel_Refresh];
        PART_RadAll.Content = Core.Lang[LangId.TagPanel_MatchAll];
        PART_RadAny.Content = Core.Lang[LangId.TagPanel_MatchAny];
        PART_Search.PlaceholderText = Core.Lang[LangId._TypeToFilter];

        var selected = PART_CmbSource.SelectedIndex;
        _suppressUiEvents = true;
        PART_CmbSource.Items.Clear();
        PART_CmbSource.Items.Add(Core.Lang[LangId.TagPanel_Source_GoogleVision]);
        PART_CmbSource.Items.Add(Core.Lang[LangId.TagPanel_Source_Ollama]);
        PART_CmbSource.Items.Add(Core.Lang[LangId.TagPanel_Source_Both]);
        PART_CmbSource.SelectedIndex = selected < 0 ? (int)_config.Source : selected;
        _suppressUiEvents = false;
    }


    private async Task ShowSettingsAsync()
    {
        var window = new MysqlTagPanelSettingsWindow(_config);
        var owner = TopLevel.GetTopLevel(this) as PhWindow;
        var result = await window.ShowAsync(owner);
        if (result != DialogExitCode.OK) return;

        _config.CopyFrom(window.ResultConfig);
        _config.Save();
        ApplyConfigToUi();
        await RefreshAsync();
        await RefreshCurrentPhotoAsync();
    }


    private async Task RefreshAsync()
    {
        if (string.IsNullOrWhiteSpace(_config.User))
        {
            SetStatus(Core.Lang[LangId.TagPanel_NeedCredentials]);
            return;
        }

        var token = ResetToken(ref _queryCts);
        SetStatus(Core.Lang[LangId.TagPanel_Connecting]);

        try
        {
            var client = new MysqlTagDbClient(_config);
            _schema = await client.ProbeSchemaAsync(token).ConfigureAwait(false);

            var source = ReadSource();
            var tags = await client.GetTagCountsAsync(source, _schema, _config.MinScore, token).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _allTags.Clear();
                _allTags.AddRange(tags);
                ApplyTagFilter();
                PART_NumMinScore.IsEnabled = source != MysqlTagSource.Ollama;
                SetStatus(BuildSchemaStatus());
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
                SetStatus($"{Core.Lang[LangId.TagPanel_ConnectionFailed]} {ex.Message}"));
        }
    }


    private async Task ApplySelectedTagsAsync(IReadOnlyList<string>? tagsOverride = null)
    {
        var tags = tagsOverride ?? GetSelectedTags();
        if (tags.Count == 0) return;

        var token = ResetToken(ref _queryCts);
        SetStatus(Core.Lang[LangId.TagPanel_Connecting]);

        try
        {
            var client = new MysqlTagDbClient(_config);
            if (!_schema.HasTags && !_schema.HasOllamaTags)
            {
                _schema = await client.ProbeSchemaAsync(token).ConfigureAwait(false);
            }

            var result = await client.QueryPhotosAsync(
                tags, ReadSource(), ReadMatchMode(), _schema, _config.MinScore, _config.QueryLimit, token)
                .ConfigureAwait(false);

            var localPaths = result.Files
                .Select(f => MysqlTagPathMapper.ToLocalPath(_config.MountRoot, _config.SharePrefix, f.Prefix, f.File))
                .ToList();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (localPaths.Count == 0)
                {
                    SetStatus(Core.Lang[LangId.TagPanel_NoMatches]);
                    return;
                }

                App.MainWindow.PART_MainView.LoadExplicitPhotoList(localPaths, out var missingCount);

                var status = Core.Lang[LangId.TagPanel_LoadedPhotos, localPaths.Count - missingCount];
                if (result.TotalCount > result.Files.Count)
                {
                    status += " " + Core.Lang[LangId.TagPanel_QueryCapped, result.Files.Count, result.TotalCount];
                }
                if (missingCount > 0)
                {
                    status += " " + Core.Lang[LangId.TagPanel_MissingFiles, missingCount];
                }
                SetStatus(status);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
                SetStatus($"{Core.Lang[LangId.TagPanel_ConnectionFailed]} {ex.Message}"));
        }
    }


    private async void Viewer_PhotoLoading(ViewerControl sender, PhotoLoadingEventArgs e)
    {
        if (e.State != PhotoState.Loaded && e.Photo.Error is null) return;
        await RefreshCurrentPhotoAsync();
    }


    private async Task RefreshCurrentPhotoAsync()
    {
        var token = ResetToken(ref _photoCts);
        var currentPath = Core.Photos.CurrentFilePath;

        if (string.IsNullOrWhiteSpace(currentPath))
        {
            await SetCurrentPhotoUiAsync(Core.Lang[LangId.TagPanel_NoPhoto], [], []);
            return;
        }

        if (!MysqlTagPathMapper.TryGetRelativePath(currentPath, _config.MountRoot, out var relative))
        {
            await SetCurrentPhotoUiAsync(Core.Lang[LangId.TagPanel_OutsideMount], [], []);
            return;
        }

        if (string.IsNullOrWhiteSpace(_config.User))
        {
            await SetCurrentPhotoUiAsync(Core.Lang[LangId.TagPanel_NeedCredentials], [], []);
            return;
        }

        try
        {
            var hash = MysqlTagPathMapper.ComputeFileNameHash(relative);
            var client = new MysqlTagDbClient(_config);
            if (!_schema.HasTags && !_schema.HasOllamaTags)
            {
                _schema = await client.ProbeSchemaAsync(token).ConfigureAwait(false);
            }

            var info = await client.GetCurrentPhotoTagsAsync(hash, _schema, _config.MinScore, token)
                .ConfigureAwait(false);

            if (!info.FoundInDatabase)
            {
                await SetCurrentPhotoUiAsync(Core.Lang[LangId.TagPanel_NotInDatabase], [], []);
                return;
            }

            var chips = new List<(string Label, string Tag)>();
            foreach (var tag in info.VisionTags) chips.Add((tag, tag));

            var multiModel = info.OllamaTags.Select(t => t.Model).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
            foreach (var tag in info.OllamaTags)
            {
                var label = multiModel ? $"{tag.Tag} ({tag.Model})" : tag.Tag;
                chips.Add((label, tag.Tag));
            }

            var captions = info.Captions
                .Select(c => info.Captions.Count > 1 ? $"{c.Model}: {c.Caption}" : c.Caption)
                .ToList();

            await SetCurrentPhotoUiAsync(string.Empty, chips, captions);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await SetCurrentPhotoUiAsync(ex.Message, [], []);
        }
    }


    private async Task SetCurrentPhotoUiAsync(
        string status, IReadOnlyList<(string Label, string Tag)> chips, IReadOnlyList<string> captions)
    {
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            PART_CurrentStatus.Text = status;
            PART_CurrentStatus.IsVisible = !string.IsNullOrWhiteSpace(status);
            PART_CurrentTags.Children.Clear();

            foreach (var chip in chips)
            {
                var btn = new PhChip
                {
                    Text = chip.Label,
                    Margin = new Avalonia.Thickness(0, 0, 4, 4),
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                };
                var tag = chip.Tag;
                btn.PointerPressed += async (_, _) => await ApplySelectedTagsAsync([tag]);
                PART_CurrentTags.Children.Add(btn);
            }

            PART_Caption.Text = captions.Count == 0 ? string.Empty : string.Join(Environment.NewLine + Environment.NewLine, captions);
        });
    }


    private void ApplyTagFilter()
    {
        var query = PART_Search.Text?.Trim() ?? string.Empty;
        IEnumerable<MysqlTagCount> items = _allTags;
        if (!string.IsNullOrEmpty(query))
        {
            items = _allTags.Where(t => t.Tag.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        PART_TagList.ItemsSource = items.ToList();
    }


    private List<string> GetSelectedTags()
    {
        var tags = new List<string>();
        if (PART_TagList.SelectedItems is null) return tags;

        foreach (var item in PART_TagList.SelectedItems)
        {
            if (item is MysqlTagCount tag) tags.Add(tag.Tag);
        }

        return tags;
    }


    private MysqlTagSource ReadSource()
    {
        var index = PART_CmbSource.SelectedIndex;
        return index switch
        {
            1 => MysqlTagSource.Ollama,
            2 => MysqlTagSource.Both,
            _ => MysqlTagSource.GoogleVision,
        };
    }


    private MysqlTagMatchMode ReadMatchMode()
        => PART_RadAny.IsChecked == true ? MysqlTagMatchMode.Any : MysqlTagMatchMode.All;


    private string BuildSchemaStatus()
    {
        var source = ReadSource();
        if (source != MysqlTagSource.GoogleVision && !_schema.HasOllamaTags)
        {
            return Core.Lang[LangId.TagPanel_OllamaMissing];
        }

        if (!_schema.HasOllamaCaptions)
        {
            return Core.Lang[LangId.TagPanel_Connected] + " " + Core.Lang[LangId.TagPanel_OllamaCaptionsMissing];
        }

        return Core.Lang[LangId.TagPanel_Connected];
    }


    private void SetStatus(string text) => PART_Status.Text = text;


    private static ViewerControl? GetViewer()
        => App.MainWindow?.PART_MainView?.PART_Viewer;


    private static CancellationToken ResetToken(ref CancellationTokenSource? cts)
    {
        Cancel(ref cts);
        cts = new CancellationTokenSource();
        return cts.Token;
    }


    private static void Cancel(ref CancellationTokenSource? cts)
    {
        try { cts?.Cancel(); } catch { }
        cts?.Dispose();
        cts = null;
    }
}
