namespace Runeforge.Sim;

/// <summary>The Lua 5.1 and WoW base library written in Lua. The host adds <c>print</c> and <c>GetTime</c> natively.</summary>
internal static class BaseLibrary
{
    public const string Source = """
        unpack = unpack or table.unpack
        table.getn = table.getn or function(t) return #t end
        table.wipe = table.wipe or function(t) for k in pairs(t) do t[k] = nil end return t end

        tinsert = table.insert
        tremove = table.remove
        wipe = function(t) for k in pairs(t) do t[k] = nil end return t end
        sort = table.sort
        concat = table.concat

        strlen = string.len
        strupper = string.upper
        strlower = string.lower
        strfind = string.find
        strsub = string.sub
        strbyte = string.byte
        strchar = string.char
        strrep = string.rep
        strmatch = string.match
        gsub = string.gsub
        gmatch = string.gmatch
        format = string.format
        string.gfind = string.gfind or string.gmatch

        abs = math.abs
        ceil = math.ceil
        floor = math.floor
        max = math.max
        min = math.min
        sqrt = math.sqrt
        sin = math.sin
        cos = math.cos
        random = math.random
        mod = function(a, b) return a - math.floor(a / b) * b end
        fmod = math.fmod or mod

        bit = bit32 or bit

        function strsplit(delim, str, pieces)
          local results, pos = {}, 1
          local set = "[" .. (delim:gsub("[%]%^%-%%]", "%%%0")) .. "]"
          while true do
            if pieces and #results >= pieces - 1 then break end
            local s, e = string.find(str, set, pos)
            if not s then break end
            results[#results + 1] = string.sub(str, pos, s - 1)
            pos = e + 1
          end
          results[#results + 1] = string.sub(str, pos)
          return unpack(results)
        end

        function strjoin(delim, ...)
          local parts = {}
          for i = 1, select("#", ...) do parts[i] = tostring((select(i, ...))) end
          return table.concat(parts, delim)
        end

        function strtrim(s, chars)
          local set = chars and ("[" .. (chars:gsub("[%]%^%-%%]", "%%%0")) .. "]") or "%s"
          return (s:gsub("^" .. set .. "+", ""):gsub(set .. "+$", ""))
        end

        string.split = strsplit
        string.join = strjoin
        string.trim = strtrim

        function Mixin(object, ...)
          for i = 1, select("#", ...) do
            local mixin = select(i, ...)
            for k, v in pairs(mixin) do object[k] = v end
          end
          return object
        end

        function CreateFromMixin(mixin, ...)
          return Mixin({}, mixin, ...)
        end

        function securecall(f, ...)
          if type(f) == "string" then f = _G[f] end
          return f(...)
        end

        local function Absorbing(path)
          return setmetatable({}, {
            __index = function(_, key)
              local full = path .. "." .. tostring(key)
              return function() __missing(full) return nil end
            end,
            __call = function() __missing(path) return nil end,
          })
        end
        setmetatable(_G, {
          __index = function(globals, key)
            if type(key) == "string" and string.sub(key, 1, 2) == "C_" then
              local absorbed = Absorbing(key)
              rawset(globals, key, absorbed)
              return absorbed
            end
            return nil
          end,
        })

        C_Logger = {}
        local function logText(...)
          local ok, text = pcall(string.format, ...)
          return ok and text or tostring((...))
        end
        function C_Logger.Error(...) __logError(logText(...)) end
        function C_Logger.Warn() end
        function C_Logger.Info() end
        function C_Logger.Debug() end
        function C_Logger.Trace() end

        function tinvert(t)
          local inverted = {}
          for k, v in pairs(t) do inverted[v] = k end
          return inverted
        end
        function tIndexOf(t, value) for i, v in ipairs(t) do if v == value then return i end end end
        function tDeleteItem(t, value)
          local removed = 0
          for i = #t, 1, -1 do if t[i] == value then table.remove(t, i) removed = removed + 1 end end
          return removed
        end

        function issecurevariable() return false end
        function tContains(t, value) for _, v in ipairs(t) do if v == value then return true end end return false end
        function CopyTable(t)
          local copy = {}
          for k, v in pairs(t) do copy[k] = type(v) == "table" and CopyTable(v) or v end
          return copy
        end
        """;
}
