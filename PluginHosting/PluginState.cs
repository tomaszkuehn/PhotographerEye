using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ImgViewer.Plugins;
using ImgViewer.Services;

namespace ImgViewer;

/// <summary>
/// Per-photo plugin edit state. Keys are namespaced: values/text "pluginId:filterId/paramId", active/order "pluginId:filterId",
/// masks by "pluginId:filterId". Data of plugins that are not loaded is kept untouched (never pruned) so a photo
/// round-trips through a machine without the plugin.
/// </summary>
public sealed class PluginEditState
{
    public Dictionary<string, double> Values { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Text { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Active { get; } = new(StringComparer.Ordinal);
    /// <summary>User filter order (full ids). Filters not listed follow by their default order.</summary>
    public List<string> Order { get; } = new();
    /// <summary>Masks by owner key: a filter's full id, "core:adjustments", or an independent mask of the MASK module ("mask:N").</summary>
    public Dictionary<string, MaskSpec> Masks { get; } = new(StringComparer.Ordinal);

    /// <summary>Key prefix of a mask created in the MASK module: an independent mask, owned by no tool.</summary>
    public const string MaskLibraryPrefix = "mask:";

    /// <summary>True for the key of a mask of the MASK module (not a filter's or the panel's own mask).</summary>
    public static bool IsLibraryKey(string key) => key.StartsWith(MaskLibraryPrefix, StringComparison.Ordinal);

    /// <summary>Number in a library key ("mask:2" → 2); 0 when it is not a library key.</summary>
    public static int LibraryIndex(string key) =>
        IsLibraryKey(key) && int.TryParse(key.AsSpan(MaskLibraryPrefix.Length), out var i) ? i : 0;

    /// <summary>Next free library key ("mask:1", "mask:2", …). Creating that mask touches no other mask and no tool.</summary>
    public string NewLibraryMaskKey()
    {
        int n = 1;
        while (Masks.ContainsKey(MaskLibraryPrefix + n)) n++;
        return MaskLibraryPrefix + n;
    }

    public static string Key(string filterFullId, string paramId) => filterFullId + "/" + paramId;

    public static string PluginIdOf(string key)
    {
        int c = key.IndexOf(':');
        return c > 0 ? key.Substring(0, c) : "";
    }

    public bool IsEmpty => Values.Count == 0 && Text.Count == 0 && Active.Count == 0 && Order.Count == 0 && Masks.Count == 0;

    public double GetValue(Registered<FilterDescriptor> f, ParamDef d) =>
        Values.TryGetValue(Key(f.FullId, d.Id), out var v) ? v : d.Default;

    public string GetText(Registered<FilterDescriptor> f, ParamDef d) =>
        Text.TryGetValue(Key(f.FullId, d.Id), out var v) && v is not null ? v : d.DefaultText;

    public void SetValue(Registered<FilterDescriptor> f, ParamDef d, double v)
    {
        var k = Key(f.FullId, d.Id);
        if (Math.Abs(v - d.Default) < 1e-9) Values.Remove(k);
        else Values[k] = v;
    }

    public void SetText(Registered<FilterDescriptor> f, ParamDef d, string? v)
    {
        var k = Key(f.FullId, d.Id);
        if (v is null || v == d.DefaultText) Text.Remove(k);
        else Text[k] = v;
    }

    public FilterParams ParamsFor(Registered<FilterDescriptor> f)
    {
        var values = new Dictionary<string, double>();
        var text = new Dictionary<string, string>();
        foreach (var d in f.D.Params)
        {
            if (d.IsText) text[d.Id] = GetText(f, d);
            else values[d.Id] = GetValue(f, d);
        }
        return new FilterParams(f.D.Params, values, text);
    }

    /// <summary>True when the filter's parameters (or toggle) differ from defaults - ignoring IsIdentity.</summary>
    public bool IsFilterOn(Registered<FilterDescriptor> f)
    {
        if (IsBaseOn(f)) return true;
        if (f.D.Placement == FilterPlacement.Toolbar || f.D.Params.Count == 0) return false;
        return OwnValueMasks(f).Any(m => IsOwnOn(f, m.Key));
    }

    /// <summary>True when the filter's own value set (the whole scope: the whole photo or its mask) differs from the defaults.</summary>
    public bool IsBaseOn(Registered<FilterDescriptor> f)
    {
        if (f.D.Placement == FilterPlacement.Toolbar || f.D.Params.Count == 0)
            return Active.Contains(f.FullId);
        foreach (var d in f.D.Params)
        {
            if (d.IsText)
            {
                if (Text.TryGetValue(Key(f.FullId, d.Id), out var t) && t != d.DefaultText) return true;
            }
            else if (Values.TryGetValue(Key(f.FullId, d.Id), out var v) && Math.Abs(v - d.Default) > 1e-9) return true;
        }
        return false;
    }

    public bool IsFilterActive(Registered<FilterDescriptor> f)
    {
        if (f.Owner is { Faulted: true }) return false;
        if (BaseActive(f)) return true;
        // the own values of masks turn the tool on inside them (each set checked on its own)
        foreach (var (key, _) in OwnValueMasks(f))
            if (OwnActive(f, key)) return true;
        return false;
    }

    /// <summary>True when the tool's own value set is on and changes the photo (the IsIdentity check).</summary>
    public bool BaseActive(Registered<FilterDescriptor> f)
    {
        if (f.Owner is { Faulted: true } || !IsBaseOn(f)) return false;
        return !RunsIdentity(f, ParamsFor(f));
    }

    /// <summary>False when the IsIdentity check says the parameters change nothing (a failed check counts as identity, like the whole filter today).</summary>
    public bool RunsIdentity(Registered<FilterDescriptor> f, FilterParams p)
    {
        var id = f.D.IsIdentity;
        if (id is null) return false;
        try
        {
            return id(p);
        }
        catch (Exception ex)
        {
            PluginManager.Instance.ReportFailure(f.Owner, $"{f.FullId} IsIdentity", ex);
            return true;
        }
    }

    public bool HasEffect(PluginRegistry reg) => reg.Filters.Any(IsFilterActive);

    public bool HasEffect(PluginRegistry reg, FilterStage stage) => reg.Filters.Any(f => f.D.Stage == stage && IsFilterActive(f));

    /// <summary>Clears the filter's settings; its mask too unless <paramref name="keepMask"/> (masks linked to it then get their own copy).</summary>
    public void ResetFilter(Registered<FilterDescriptor> f, bool keepMask = false)
    {
        var prefix = f.FullId + "/";
        foreach (var k in Values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) Values.Remove(k);
        foreach (var k in Text.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) Text.Remove(k);
        Active.Remove(f.FullId);
        // the values it left in other masks go too, or the tool would stay on there with no slider showing it
        foreach (var k in Masks.Keys.ToList()) DropOwn(f.FullId, k);
        if (keepMask) return;
        DetachLinksTo(f.FullId);
        Masks.Remove(f.FullId);
    }

    public MaskSpec? MaskFor(Registered<FilterDescriptor> f) =>
        f.D.SupportsMask && Masks.TryGetValue(f.FullId, out var m) ? Resolve(m) : null;

    /// <summary>
    /// The filter's parameters inside a mask: the mask's own values (<see cref="MaskSpec.Plugin"/>) replace the tool's;
    /// a parameter the mask does not set keeps the tool's value.
    /// </summary>
    public FilterParams ParamsForMask(Registered<FilterDescriptor> f, string maskKey)
    {
        Masks.TryGetValue(maskKey, out var m);
        var local = m?.Plugin;
        var localText = m?.PluginText;
        var values = new Dictionary<string, double>();
        var text = new Dictionary<string, string>();
        foreach (var d in f.D.Params)
        {
            if (d.IsText) text[d.Id] = localText is { } tx && tx.TryGetValue(Key(f.FullId, d.Id), out var t) ? t : GetText(f, d);
            else values[d.Id] = local is { } pl && pl.TryGetValue(Key(f.FullId, d.Id), out var v) ? v : GetValue(f, d);
        }
        return new FilterParams(f.D.Params, values, text);
    }

    /// <summary>
    /// Masks whose own values (<see cref="MaskSpec.Plugin"/>) apply to <paramref name="f"/>: the mask's key and its
    /// resolved shape (inverted when the set belongs outside it). The tool's own mask entry, the mask the tool is linked
    /// to now (its sliders decide there) and shapes that resolve to nothing (a link to a removed mask) are not among them.
    /// </summary>
    public List<(string Key, MaskSpec Shape)> OwnValueMasks(Registered<FilterDescriptor> f)
    {
        var list = new List<(string, MaskSpec)>();
        if (!f.D.SupportsMask || f.D.Params.Count == 0) return list;
        string? linked = Masks.TryGetValue(f.FullId, out var entry) && entry.Kind == MaskRender.Link ? entry.Ref : null;
        foreach (var kv in Masks)
        {
            if (kv.Key == f.FullId || kv.Key == linked || !HasOwn(f.FullId, kv.Key)) continue;
            if (Resolve(kv.Value) is not { } shape) continue;
            list.Add((kv.Key, kv.Value.PluginInvert?.Contains(f.FullId) == true ? shape with { Invert = !shape.Invert } : shape));
        }
        return list;
    }

    /// <summary>
    /// The mask that actually applies: a "link" mask gives the mask of its <see cref="MaskSpec.Ref"/> (inverted when the
    /// link is inverted); a link to a missing mask or to another link gives null (whole photo).
    /// </summary>
    public MaskSpec? Resolve(MaskSpec? m)
    {
        if (m is null || string.IsNullOrEmpty(m.Kind)) return null;
        if (m.Kind != MaskRender.Link) return m;
        if (m.Ref is null || !Masks.TryGetValue(m.Ref, out var src) || src is null || string.IsNullOrEmpty(src.Kind) || src.Kind == MaskRender.Link)
            return null;
        return m.Invert ? src with { Invert = !src.Invert } : src;
    }

    /// <summary>True when the mask of <paramref name="maskKey"/> carries own values of the filter.</summary>
    public bool HasOwn(string filterId, string maskKey)
    {
        if (!Masks.TryGetValue(maskKey, out var m)) return false;
        string prefix = filterId + "/";
        return m.Plugin?.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal)) == true
            || m.PluginText?.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal)) == true;
    }

    /// <summary>True when the filter's parameters inside the mask differ from the defaults (at defaults the tool is off there).</summary>
    private bool IsOwnOn(Registered<FilterDescriptor> f, string maskKey)
    {
        var p = ParamsForMask(f, maskKey);
        return f.D.Params.Any(d => d.IsText ? p.GetText(d.Id) != d.DefaultText : Math.Abs(p.Get(d.Id) - d.Default) > 1e-9);
    }

    /// <summary>True when the filter's own set in the mask changes the photo; otherwise the photo stays untouched inside it.</summary>
    public bool OwnActive(Registered<FilterDescriptor> f, string maskKey) =>
        IsOwnOn(f, maskKey) && !RunsIdentity(f, ParamsForMask(f, maskKey));

    /// <summary>Removes the filter's own values from the mask; the own values of other tools stay.</summary>
    public void DropOwn(string filterId, string maskKey)
    {
        if (!Masks.TryGetValue(maskKey, out var m)) return;
        if (!HasOwn(filterId, maskKey) && m.PluginInvert?.Contains(filterId) != true) return;
        string prefix = filterId + "/";
        static Dictionary<string, T>? Rest<T>(Dictionary<string, T>? d, string prefix)
        {
            var r = d?.Where(kv => !kv.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            return r is { Count: > 0 } ? r : null;
        }
        var inv = m.PluginInvert?.Where(id => id != filterId).ToList();
        Masks[maskKey] = m with { Plugin = Rest(m.Plugin, prefix), PluginText = Rest(m.PluginText, prefix), PluginInvert = inv is { Count: > 0 } ? inv : null };
    }

    /// <summary>
    /// The tool's current values become its own set in the mask. Every parameter is written (defaults included): with a
    /// partial set a later change of the tool's slider would leak through <see cref="ParamsForMask"/> into this mask.
    /// </summary>
    private void StoreOwn(Registered<FilterDescriptor> f, string maskKey, bool invert)
    {
        DropOwn(f.FullId, maskKey);
        if (!IsBaseOn(f)) return; // off: nothing to keep
        var m = Masks[maskKey];
        var values = CopyAdjust(m.Plugin) ?? new Dictionary<string, double>(StringComparer.Ordinal);
        var text = m.PluginText is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(m.PluginText);
        foreach (var d in f.D.Params)
        {
            if (d.IsText) text[Key(f.FullId, d.Id)] = GetText(f, d);
            else values[Key(f.FullId, d.Id)] = GetValue(f, d);
        }
        var inv = m.PluginInvert?.ToList() ?? new List<string>();
        if (invert) inv.Add(f.FullId);
        Masks[maskKey] = m with
        {
            Plugin = values.Count > 0 ? values : null,
            PluginText = text.Count > 0 ? text : null,
            PluginInvert = inv.Count > 0 ? inv : null
        };
    }

    /// <summary>The tool's own set in the mask becomes the tool's values. Returns whether the set belongs outside the mask.</summary>
    private bool AdoptOwn(Registered<FilterDescriptor> f, string maskKey)
    {
        var p = ParamsForMask(f, maskKey);
        bool inv = Masks[maskKey].PluginInvert?.Contains(f.FullId) == true;
        foreach (var d in f.D.Params)
        {
            if (d.IsText) SetText(f, d, p.GetText(d.Id));
            else SetValue(f, d, p.Get(d.Id));
        }
        DropOwn(f.FullId, maskKey);
        return inv;
    }

    /// <summary>
    /// The mask active on the photo changed: a tool scoped to another mask follows the user there. The mask it leaves
    /// keeps the values it showed (they become the mask's own set, <see cref="MaskSpec.Plugin"/>). A mask picked for the
    /// first time starts from the plugin's default values; a revisited one keeps what it showed (its own set dissolves
    /// into the tool's values), so nothing on the photo changes and the tool's sliders point at the picked mask. Only a
    /// link scope moves; an own shape stands and a whole-photo tool is untouched. A tool without values of its own (a
    /// switch like Negative) stays where it is too: it could not be left on in one mask and off in the other.
    /// </summary>
    public void MoveToolMaskTo(Registered<FilterDescriptor> f, string maskKey)
    {
        if (!f.D.SupportsMask || f.D.Params.Count == 0 || f.D.Placement == FilterPlacement.Toolbar) return;
        if (!Masks.TryGetValue(f.FullId, out var entry) || entry.Kind != MaskRender.Link || entry.Ref is not { } old || old == maskKey) return;
        if (!IsShape(maskKey) || !IsShape(old)) return;
        StoreOwn(f, old, entry.Invert);
        if (entry.Adjust is { Count: > 0 }) KeepLinkAdjust(entry, old);
        bool invert = false;
        if (HasOwn(f.FullId, maskKey)) invert = AdoptOwn(f, maskKey);
        else
        {
            // a new mask for this tool: it starts from the plugin's default values
            foreach (var d in f.D.Params)
            {
                Values.Remove(Key(f.FullId, d.Id));
                Text.Remove(Key(f.FullId, d.Id));
            }
        }
        Masks[f.FullId] = entry with { Ref = maskKey, Invert = invert, Adjust = null };
    }

    /// <summary>
    /// The user limits the tool to the mask of <paramref name="maskKey"/>: a tool already linked to a mask moves there
    /// (<see cref="MoveToolMaskTo"/>), any other one gets the link (<see cref="LinkToolTo"/>).
    /// </summary>
    public void ScopeToolTo(Registered<FilterDescriptor> f, string maskKey, bool invert = false)
    {
        MoveToolMaskTo(f, maskKey);
        if (!Masks.TryGetValue(f.FullId, out var cur) || cur.Kind != MaskRender.Link || cur.Ref != maskKey) LinkToolTo(f, maskKey, invert);
    }

    private bool IsShape(string key) => Masks.TryGetValue(key, out var m) && !string.IsNullOrEmpty(m.Kind) && m.Kind != MaskRender.Link;

    /// <summary>
    /// STANDARD / DETAIL values stored on a tool's link stay on the area they were made for: on the mask itself, or on a
    /// mask of their own when that mask has such values already or the link was inverted.
    /// </summary>
    private void KeepLinkAdjust(MaskSpec link, string maskKey)
    {
        var src = Masks[maskKey];
        if (!link.Invert && src.Adjust is not { Count: > 0 }) Masks[maskKey] = src with { Adjust = CopyAdjust(link.Adjust) };
        else Masks[NewLibraryMaskKey()] = ShapeWithOwn(src, null) with { Invert = src.Invert ^ link.Invert, Adjust = CopyAdjust(link.Adjust) };
    }

    /// <summary>
    /// Scopes the tool to an existing mask because the user asked for it. Values the tool left in that mask earlier are
    /// taken over when the tool is off, otherwise the tool's current values replace them: one set per mask, the one the
    /// sliders show. Values stored on the tool's mask entry itself stay on it. False when there is no such mask.
    /// </summary>
    public bool LinkToolTo(Registered<FilterDescriptor> f, string maskKey, bool invert = false)
    {
        if (maskKey == f.FullId || !IsShape(maskKey)) return false;
        if (HasOwn(f.FullId, maskKey))
        {
            if (IsBaseOn(f)) DropOwn(f.FullId, maskKey);
            else invert ^= AdoptOwn(f, maskKey);
        }
        Masks.TryGetValue(f.FullId, out var was);
        Masks[f.FullId] = ShapeWithOwn(new MaskSpec { Kind = MaskRender.Link, Ref = maskKey, Invert = invert }, was);
        return true;
    }

    /// <summary>Keys of the masks linked to the mask of <paramref name="key"/>.</summary>
    public List<string> LinksTo(string key) =>
        Masks.Where(kv => kv.Value is { Kind: MaskRender.Link } l && l.Ref == key).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Before the mask of <paramref name="key"/> is removed or replaced: the masks linked to it become their own copies
    /// of it (with their invert), so they keep looking the same.
    /// </summary>
    public void DetachLinksTo(string key)
    {
        var links = LinksTo(key);
        if (links.Count == 0) return;
        foreach (var k in links) MakeOwnCopy(k);
    }

    /// <summary>
    /// A linked mask becomes a mask of its own with the same shape; the values stored on the link stay, those of the
    /// mask it used are not copied. A link to nothing is removed (whole photo). False when it was removed.
    /// </summary>
    public bool MakeOwnCopy(string key)
    {
        if (!Masks.TryGetValue(key, out var l) || l.Kind != MaskRender.Link) return Masks.ContainsKey(key);
        if (Resolve(l) is not { } r) { Masks.Remove(key); return false; }
        if (l.Ref is { } src) DropOwn(key, src);
        Masks[key] = ShapeWithOwn(r, l);
        return true;
    }

    /// <summary>Filters of one stage in execution order.</summary>
    public List<Registered<FilterDescriptor>> Ordered(PluginRegistry reg, FilterStage stage)
    {
        var list = reg.Filters.Where(f => f.D.Stage == stage).ToList();
        return SortByOrder(list);
    }

    public List<Registered<FilterDescriptor>> SortByOrder(List<Registered<FilterDescriptor>> list)
    {
        var pos = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Order.Count; i++) pos.TryAdd(Order[i], i);
        var defaultIndex = list.Select((f, i) => (f, i)).ToDictionary(t => t.f.FullId, t => t.i);
        return list
            .OrderBy(f => pos.TryGetValue(f.FullId, out var p) ? 0 : 1)
            .ThenBy(f => pos.TryGetValue(f.FullId, out var p) ? p : 0)
            .ThenBy(f => f.D.Order)
            .ThenBy(f => defaultIndex[f.FullId])
            .ToList();
    }

    /// <summary>Move a filter up (-1) or down (+1) inside its stage; stores the full order of that stage.</summary>
    public bool Move(PluginRegistry reg, Registered<FilterDescriptor> f, int delta)
    {
        var stage = Ordered(reg, f.D.Stage);
        int i = stage.FindIndex(x => x.FullId == f.FullId);
        int j = i + delta;
        if (i < 0 || j < 0 || j >= stage.Count) return false;
        (stage[i], stage[j]) = (stage[j], stage[i]);
        SetStageOrder(reg, f.D.Stage, stage.Select(x => x.FullId).ToList());
        return true;
    }

    /// <summary>Stores the full order of one stage (ids of all its loaded filters, first to last).</summary>
    public void SetStageOrder(PluginRegistry reg, FilterStage stage, List<string> ids)
    {
        // Ids of other stages and of plugins that are not loaded stay; this stage is rewritten in full.
        var stageIds = new HashSet<string>(reg.Filters.Where(x => x.D.Stage == stage).Select(x => x.FullId), StringComparer.Ordinal);
        var rest = Order.Where(id => !stageIds.Contains(id)).ToList();
        Order.Clear();
        Order.AddRange(rest);
        Order.AddRange(ids.Where(stageIds.Contains));
    }

    /// <summary>
    /// Text identifying everything the active filters of <paramref name="stage"/> render from (order, parameters,
    /// masks): equal keys give equal output for the same input buffer.
    /// </summary>
    public string StageKey(PluginRegistry reg, FilterStage stage)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var f in Ordered(reg, stage))
        {
            if (!IsFilterActive(f)) continue;
            sb.Append(f.FullId).Append('{');
            foreach (var d in f.D.Params)
            {
                sb.Append(d.Id).Append('=');
                if (d.IsText) sb.Append(GetText(f, d).Replace(";", ";;"));
                else sb.Append(GetValue(f, d).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(';');
            }
            if (MaskFor(f) is { } m) sb.Append("mask=").Append(JsonSerializer.Serialize(ShapeOnly(m)));
            foreach (var (key, shape) in OwnValueMasks(f))
            {
                var p = ParamsForMask(f, key);
                sb.Append("own=").Append(JsonSerializer.Serialize(ShapeOnly(shape))).Append('[');
                foreach (var d in f.D.Params)
                {
                    sb.Append(d.Id).Append('=');
                    if (d.IsText) sb.Append(p.GetText(d.Id).Replace(";", ";;"));
                    else sb.Append(p.Get(d.Id).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    sb.Append(';');
                }
                sb.Append(']');
            }
            sb.Append('}');
        }
        return sb.ToString();
    }

    public void Clear()
    {
        Values.Clear();
        Text.Clear();
        Active.Clear();
        Order.Clear();
        Masks.Clear();
    }

    public PluginEditState Clone()
    {
        var c = new PluginEditState();
        c.CopyFrom(this);
        return c;
    }

    public void CopyFrom(PluginEditState o)
    {
        Clear();
        foreach (var kv in o.Values) Values[kv.Key] = kv.Value;
        foreach (var kv in o.Text) Text[kv.Key] = kv.Value;
        foreach (var a in o.Active) Active.Add(a);
        Order.AddRange(o.Order);
        foreach (var kv in o.Masks) Masks[kv.Key] = CloneMask(kv.Value);
    }

    public static MaskSpec CloneMask(MaskSpec m) => m with
    {
        P = m.P is null ? null : (double[])m.P.Clone(),
        Strokes = m.Strokes?.Select(s => (double[])s.Clone()).ToList(),
        Values = m.Values is null ? null : new Dictionary<string, double>(m.Values),
        Text = m.Text is null ? null : new Dictionary<string, string>(m.Text),
        Adjust = CopyAdjust(m.Adjust),
        Plugin = CopyAdjust(m.Plugin),
        PluginText = m.PluginText is null ? null : new Dictionary<string, string>(m.PluginText),
        PluginInvert = m.PluginInvert is null ? null : new List<string>(m.PluginInvert)
    };

    /// <summary>The mask without the values stored on it: only what decides which pixels it covers.</summary>
    public static MaskSpec ShapeOnly(MaskSpec m) => m with { Adjust = null, Plugin = null, PluginText = null, PluginInvert = null };

    /// <summary>
    /// A copy of the shape of <paramref name="shape"/> with the values stored on <paramref name="own"/> (none when null):
    /// a changed or copied shape never brings along values that belong to another mask.
    /// </summary>
    public static MaskSpec ShapeWithOwn(MaskSpec shape, MaskSpec? own)
    {
        var o = own is null ? null : CloneMask(own);
        return CloneMask(ShapeOnly(shape)) with
        {
            Ref = shape.Kind == MaskRender.Link ? shape.Ref : null,
            Adjust = o?.Adjust, Plugin = o?.Plugin, PluginText = o?.PluginText, PluginInvert = o?.PluginInvert
        };
    }

    public static Dictionary<string, double>? CopyAdjust(Dictionary<string, double>? a) =>
        a is null ? null : new Dictionary<string, double>(a);

    public bool ContentEquals(PluginEditState o)
    {
        if (Values.Count != o.Values.Count || Text.Count != o.Text.Count || Active.Count != o.Active.Count ||
            Masks.Count != o.Masks.Count || !Order.SequenceEqual(o.Order)) return false;
        foreach (var kv in Values)
            if (!o.Values.TryGetValue(kv.Key, out var v) || Math.Abs(v - kv.Value) > 1e-9) return false;
        foreach (var kv in Text)
            if (!o.Text.TryGetValue(kv.Key, out var t) || t != kv.Value) return false;
        if (!Active.SetEquals(o.Active)) return false;
        foreach (var kv in Masks)
            if (!o.Masks.TryGetValue(kv.Key, out var m) || MaskJson(m) != MaskJson(kv.Value)) return false;
        return true;
    }

    private static string MaskJson(MaskSpec m) => JsonSerializer.Serialize(m);

    /// <summary>Plugin ids referenced by this state that are not loaded.</summary>
    public IReadOnlyList<string> MissingPlugins(PluginRegistry reg)
    {
        var ids = Values.Keys.Concat(Text.Keys).Concat(Active).Concat(Masks.Keys.Where(k => !IsLibraryKey(k)))
            .Concat(Masks.Values.SelectMany(m => m.Plugin?.Keys.AsEnumerable() ?? Array.Empty<string>()))
            .Concat(Masks.Values.SelectMany(m => m.PluginText?.Keys.AsEnumerable() ?? Array.Empty<string>()))
            .Select(PluginIdOf)
            .Where(id => id.Length > 0)
            .Distinct()
            .Where(id => !reg.HasPlugin(id))
            .ToList();
        return ids;
    }

    // ------------------------------------------------------------------
    //  .eye persistence
    // ------------------------------------------------------------------

    public void Load(EyeState? s, PluginRegistry reg)
    {
        Clear();
        if (s is null) return;
        if (s.PluginValues is not null)
            foreach (var kv in s.PluginValues)
            {
                var k = MigrateValueKey(kv.Key, reg);
                Values[k] = kv.Value;
            }
        if (s.PluginText is not null)
            foreach (var kv in s.PluginText)
                if (kv.Value is not null) Text[kv.Key] = kv.Value;
        if (s.PluginActive is not null)
            foreach (var a in s.PluginActive)
                Active.Add(MigrateFilterKey(a, reg));
        if (s.PluginOrder is not null) Order.AddRange(s.PluginOrder.Distinct());
        if (s.PluginMasks is not null)
            foreach (var kv in s.PluginMasks)
                if (kv.Value is not null) Masks[kv.Key] = CloneMask(kv.Value);
        // files of earlier versions could hold a tool's own set in the very mask the tool is linked to; the photo showed
        // that set, so it becomes the tool's values
        foreach (var kv in Masks.ToList())
            if (kv.Value is { Kind: MaskRender.Link, Ref: { } r, Invert: false } && HasOwn(kv.Key, r))
            {
                string prefix = kv.Key + "/";
                foreach (var v in Masks[r].Plugin ?? new()) if (v.Key.StartsWith(prefix, StringComparison.Ordinal)) Values[v.Key] = v.Value;
                foreach (var t in Masks[r].PluginText ?? new()) if (t.Key.StartsWith(prefix, StringComparison.Ordinal)) Text[t.Key] = t.Value;
                DropOwn(kv.Key, r);
            }
    }

    /// <summary>v1 (.eye v4) keys were "featureId" (one parameter) or "featureId/index".</summary>
    private static string MigrateValueKey(string key, PluginRegistry reg)
    {
        if (key.Contains(':')) return key;
        int slash = key.IndexOf('/');
        string fid = slash < 0 ? key : key.Substring(0, slash);
        int index = 0;
        if (slash >= 0 && !int.TryParse(key.Substring(slash + 1), out index)) return key;
        var f = reg.Filters.FirstOrDefault(x => x.LegacyId == fid);
        return f is null ? key : Key(f.FullId, "p" + index);
    }

    private static string MigrateFilterKey(string key, PluginRegistry reg)
    {
        if (key.Contains(':')) return key;
        var f = reg.Filters.FirstOrDefault(x => x.LegacyId == key);
        return f?.FullId ?? key;
    }

    public (Dictionary<string, double>? Values, List<string>? Active, Dictionary<string, string>? Text, List<string>? Order, Dictionary<string, MaskSpec>? Masks) Save()
    {
        return (
            Values.Count > 0 ? new Dictionary<string, double>(Values) : null,
            Active.Count > 0 ? Active.OrderBy(a => a, StringComparer.Ordinal).ToList() : null,
            Text.Count > 0 ? new Dictionary<string, string>(Text) : null,
            Order.Count > 0 ? new List<string>(Order) : null,
            Masks.Count > 0 ? Masks.ToDictionary(kv => kv.Key, kv => CloneMask(kv.Value)) : null);
    }

    // ------------------------------------------------------------------
    //  Presets
    // ------------------------------------------------------------------

    /// <summary>Resolve "filterId/param" (relative to <paramref name="pluginId"/>) or "pluginId:filterId/param".</summary>
    public static string ResolveKey(string key, string? pluginId)
    {
        if (key.Contains(':') || string.IsNullOrEmpty(pluginId)) return key;
        return pluginId + ":" + key;
    }
}
