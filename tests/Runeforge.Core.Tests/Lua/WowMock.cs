using MoonSharp.Interpreter;

namespace Runeforge.Core.Tests.Lua;

/// <summary>
/// A recording mock of the WoW 3.3.5a frame API, run under a managed Lua interpreter. It implements only what 3.3.5a
/// has, so generated code that calls <c>SetShown</c>, <c>SetSize</c> or anything newer fails the way it would in game.
/// </summary>
internal sealed class WowMock
{
    private const string Source = """
        _FRAMES = {}
        local frameMethods, regionMethods = {}, {}

        local function name_of(o) if type(o) == "table" then return o._name or "?" end return tostring(o) end

        local function new(kind, name, parent, isRegion, layer, inherits)
          if name ~= nil and _G[name] ~= nil then error("duplicate global frame name: " .. name .. " (existing " .. type(_G[name]) .. " " .. tostring(type(_G[name]) == "table" and _G[name]._kind) .. ", frames so far " .. #_FRAMES .. ")") end
          local o = { _kind = kind, _name = name, _parent = parent, _region = isRegion, _layer = layer,
                      _inherits = inherits, _points = {}, _shown = true }
          setmetatable(o, { __index = isRegion and regionMethods or frameMethods })
          table.insert(_FRAMES, o)
          if name ~= nil then _G[name] = o end
          return o
        end

        local function common(m)
          function m:SetWidth(w) self._w = w end
          function m:SetHeight(h) self._h = h end
          function m:SetPoint(point, a, b, c, d)
            local rel, relPoint, x, y
            if type(a) == "number" then x, y = a, b
            else rel, relPoint, x, y = a, b, c, d end
            if rel == nil then rel = self._parent end
            if type(rel) == "string" then error("SetPoint relativeTo must be a frame, got string: " .. rel) end
            table.insert(self._points, { point = point, rel = rel, relPoint = relPoint or point, x = x or 0, y = y or 0 })
          end
          function m:SetAllPoints(rel) self._all = rel or self._parent end
          function m:Show() self._shown = true end
          function m:Hide() self._shown = false end
          function m:SetAlpha(a) self._alpha = a end
        end
        common(frameMethods)
        common(regionMethods)

        function frameMethods:SetFrameStrata(s) self._strata = s end
        function frameMethods:SetFrameLevel(l) self._level = l end
        function frameMethods:SetText(t) self._text = t end
        function frameMethods:SetMinMaxValues(a, b) self._min, self._max = a, b end
        function frameMethods:SetValue(v) self._value = v end
        function frameMethods:SetStatusBarTexture(t) self._barTexture = t end
        function frameMethods:SetStatusBarColor(r, g, b, a) self._barColor = r .. "," .. g .. "," .. b .. "," .. tostring(a) end
        function frameMethods:CreateTexture(name, layer, inherits) return new("Texture", name, self, true, layer, inherits) end
        function frameMethods:CreateFontString(name, layer, inherits)
          if inherits ~= nil and not _KNOWN_TEMPLATES[inherits] then error("unknown font object: " .. inherits) end
          local r = new("FontString", name, self, true, layer, inherits)
          if inherits ~= nil then r._font = inherits end
          return r
        end

        function regionMethods:SetTexture(a, b, c, d)
          if type(a) == "number" then self._solid = a .. "," .. b .. "," .. c .. "," .. tostring(d)
          else self._texture = a end
        end
        function regionMethods:SetTexCoord(l, r, t, b) self._coords = l .. "," .. r .. "," .. t .. "," .. b end
        function regionMethods:SetVertexColor(r, g, b, a) self._vertex = r .. "," .. g .. "," .. b .. "," .. tostring(a) end
        function regionMethods:SetBlendMode(m) self._blend = m end
        function regionMethods:SetText(t)
          if self._kind == "FontString" and not self._font then error("Font not set") end
          self._text = t
        end
        function regionMethods:SetFontObject(f) self._font = f end
        function regionMethods:GetFont() return self._font end
        function regionMethods:SetJustifyH(j) self._justifyH = j end
        function regionMethods:SetJustifyV(j) self._justifyV = j end

        UIParent = new("Frame", nil, nil, false)
        UIParent._name = "UIParent"
        _G.UIParent = UIParent

        GameFontNormal = {}
        _KNOWN_TEMPLATES = { UIPanelButtonTemplate = true, GameFontNormal = true }
        _KNOWN_KINDS = { Frame = true, Button = true, CheckButton = true, EditBox = true, ScrollFrame = true,
                         Slider = true, StatusBar = true, DressUpModel = true, Cooldown = true, MessageFrame = true }
        function CreateFrame(kind, name, parent, inherits)
          if not _KNOWN_KINDS[kind] then error("unknown frame type: " .. tostring(kind)) end
          if inherits ~= nil and not _KNOWN_TEMPLATES[inherits] then error("unknown template: " .. inherits) end
          return new(kind, name, parent or UIParent, false, nil, inherits)
        end

        function Dump()
          local lines = {}
          for i, o in ipairs(_FRAMES) do
            if o ~= UIParent then
              local parts = { o._kind, o._name or "-", "parent=" .. (o._parent and name_of(o._parent) or "-") }
              if o._w or o._h then table.insert(parts, "size=" .. tostring(o._w or 0) .. "x" .. tostring(o._h or 0)) end
              for _, p in ipairs(o._points) do
                table.insert(parts, "pt=" .. p.point .. ">" .. name_of(p.rel) .. ":" .. p.relPoint .. ":" .. p.x .. ":" .. p.y)
              end
              if o._all then table.insert(parts, "all=" .. name_of(o._all)) end
              if o._strata then table.insert(parts, "strata=" .. o._strata) end
              if o._level then table.insert(parts, "level=" .. o._level) end
              if o._shown == false then table.insert(parts, "hidden") end
              if o._layer then table.insert(parts, "layer=" .. o._layer) end
              if o._inherits then table.insert(parts, "inherits=" .. o._inherits) end
              if o._texture then table.insert(parts, "tex=" .. o._texture) end
              if o._solid then table.insert(parts, "solid=" .. o._solid) end
              if o._vertex then table.insert(parts, "vertex=" .. o._vertex) end
              if o._coords then table.insert(parts, "coords=" .. o._coords) end
              if o._alpha then table.insert(parts, "alpha=" .. o._alpha) end
              if o._blend then table.insert(parts, "blend=" .. o._blend) end
              if o._text then table.insert(parts, "text=" .. o._text) end
              if o._justifyH then table.insert(parts, "justifyH=" .. o._justifyH) end
              if o._min then table.insert(parts, "range=" .. o._min .. ".." .. o._max) end
              if o._value then table.insert(parts, "value=" .. o._value) end
              if o._barTexture then table.insert(parts, "bar=" .. o._barTexture) end
              if o._barColor then table.insert(parts, "barColor=" .. o._barColor) end
              table.insert(lines, table.concat(parts, " "))
            end
          end
          return table.concat(lines, "\n")
        end
        """;

    private readonly Script _script = new(CoreModules.Preset_SoftSandbox);

    public WowMock()
    {
        _script.DoString(Source, null, "wow-mock");
    }

    public void Load(string chunkName, string code)
    {
        try
        {
            _script.DoString(code, null, chunkName);
        }
        catch (ScriptRuntimeException ex)
        {
            throw new InvalidOperationException($"{chunkName}: {ex.DecoratedMessage}", ex);
        }
    }

    public string Dump() => _script.Call(_script.Globals.Get("Dump")).String;

    public string[] Lines => Dump().Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public DynValue Global(string name) => _script.Globals.Get(name);
}
