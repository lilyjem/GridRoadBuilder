using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.UI
{
    public sealed partial class GridSettingsPanel
    {
        private UITextField _lengthField, _widthField, _presetName;
        private UIDropDown _presets;
        private UILabel _presetNotice;
        private UIButton _deletePreset;
        private List<LayoutPreset> _choices;
        private int _builtin;
        private bool _loadingPresets, _unreadable;

        private void BuildPresetPage()
        {
            _presets = CreateDropDown(14,46,340,27);
            _presets.eventSelectedIndexChanged += (c,i) =>
            {
                if (_loadingPresets || i < 0) return;
                _presetName.text = i < _builtin ? "" : _choices[i].Name;
                _deletePreset.isEnabled = i >= _builtin;
                DescribePreset(_choices[i]);
            };
            CreateSmallButton("载入所选布局",14,80,340,28).eventClick += (c,p) => LoadPreset();
            CreateLabel("自定义名称",14,128,90);
            _presetName = NumberField(108,123);
            _presetName.width = 246;
            _presetName.tooltip = "输入新名称另存。保存只会更新当前选中的同名自定义预设。";
            CreateSmallButton("保存",14,160,108,27).eventClick += (c,p) => SavePreset(false);
            CreateSmallButton("另存为",130,160,108,27).eventClick += (c,p) => SavePreset(true);
            _deletePreset = CreateSmallButton("删除所选",246,160,108,27);
            _deletePreset.eventClick += (c,p) => DeletePreset();
            _presetNotice = CreateLabel("",14,202,340);
            _presetNotice.wordWrap = true;
            _presetNotice.height = 88;
            var help = CreateLabel("内置模板沿用当前道路，单行模板会自动选择可用的单行道。自定义预设还保存路型、间距、分区、地形和接路设置，不保存城市位置。",14,302,340);
            help.wordWrap = true;
            help.height = 94;
            ReloadPresets();
        }

        private void DescribePreset(LayoutPreset preset)
        {
            _presetNotice.text = preset.Name + " · " + (preset.Optimal ? "最佳间距" : preset.X + "×" + preset.Z + " 格") +
                "\n" + GridAutomation.GetZoneModeLabel(preset.Zone);
        }

        private void ReloadPresets(string name = null)
        {
            _choices = PresetLibrary.Templates(_tool.Catalog.FirstOneWay);
            _builtin = _choices.Count;
            _unreadable = false;
            try { _choices.AddRange(PresetLibrary.Read(ModSettings.Presets.value).Items); }
            catch (Exception) { _unreadable = true; }
            int index = name == null ? 0 : _choices.FindIndex(_builtin, p => p.Name == name);
            if (index < 0) index = 0;
            _loadingPresets = true;
            var labels = new string[_choices.Count];
            for (int i = 0; i < labels.Length; i++)
                labels[i] = (i < _builtin ? "内置 · " : "自定义 · ") + _choices[i].Name;
            _presets.items = labels;
            _presets.selectedIndex = index;
            _loadingPresets = false;
            _deletePreset.isEnabled = index >= _builtin;
            _presetName.text = index < _builtin ? "" : _choices[index].Name;
            DescribePreset(_choices[index]);
            if (_unreadable) _presetNotice.text = "无法读取自定义预设，已保留原始数据。仍可载入内置模板。";
        }

        private void LoadPreset()
        {
            if (_presets.selectedIndex < 0) return;
            var preset = _choices[_presets.selectedIndex];
            ModSettings.Apply(preset);
            string warning = _tool.Catalog.Apply(preset);
            _tool.SetDimensions(preset.Length,preset.Width);
            _lengthField.text = preset.Length.ToString();
            _widthField.text = preset.Width.ToString();
            ClearFilter();
            _presetNotice.text = "已载入 " + preset.Name + "\n" + warning;
            _presetNotice.tooltip = _presetNotice.text;
        }

        private void SavePreset(bool saveAs)
        {
            if (_unreadable) { _presetNotice.text = "原预设无法读取，未覆盖。"; return; }
            try
            {
                var library = PresetLibrary.Read(ModSettings.Presets.value);
                var preset = ModSettings.Capture(_presetName.text, _tool.Catalog, _tool.FixedLength, _tool.FixedWidth);
                int index = _presets.selectedIndex;
                bool replace = !saveAs && index >= _builtin && _choices[index].Name == preset.Name.Trim();
                library.Save(preset,replace);
                ModSettings.Presets.value = library.Encode();
                ReloadPresets(preset.Name);
                _presetNotice.text = "已保存 " + preset.Name;
            }
            catch (Exception ex) { _presetNotice.text = "保存失败 " + ex.Message; }
        }

        private void DeletePreset()
        {
            int index = _presets.selectedIndex;
            if (_unreadable || index < _builtin) return;
            try
            {
                var library = PresetLibrary.Read(ModSettings.Presets.value);
                var name = _choices[index].Name;
                library.Remove(name);
                ModSettings.Presets.value = library.Encode();
                ReloadPresets();
                _presetNotice.text = "已删除 " + name;
            }
            catch (Exception ex) { _presetNotice.text = "删除失败 " + ex.Message; }
        }
    }
}
