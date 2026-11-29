using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace OniProbe
{
    /// <summary>
    /// get / set / call by dotted path, e.g. "Game.Instance.gasConduitFlow.elapsedTime" or
    /// "SpeedControlScreen.Instance.IsPaused". The longest prefix that names a type is the type.
    /// </summary>
    internal static class Reflect
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;

        private static Type FindType(string[] parts, out int used)
        {
            for (int n = Math.Min(parts.Length, 6); n >= 1; n--)
            {
                string name = string.Join(".", parts.Take(n).Select(StripIndex));
                Type t = AccessTools.TypeByName(name);
                if (t != null)
                {
                    used = n;
                    return t;
                }
            }
            used = 0;
            return null;
        }

        private static string StripIndex(string seg)
        {
            int b = seg.IndexOf('[');
            return b < 0 ? seg : seg.Substring(0, b);
        }

        private static MemberInfo FindMember(Type t, string name)
        {
            for (Type c = t; c != null; c = c.BaseType)
            {
                FieldInfo f = c.GetField(name, All | BindingFlags.DeclaredOnly);
                if (f != null)
                {
                    return f;
                }
                PropertyInfo p = c.GetProperty(name, All | BindingFlags.DeclaredOnly);
                if (p != null && p.GetIndexParameters().Length == 0)
                {
                    return p;
                }
            }
            return null;
        }

        private static object Index(object o, string idx)
        {
            if (o is IList list)
            {
                return list[int.Parse(idx, CultureInfo.InvariantCulture)];
            }
            if (o is IDictionary dict)
            {
                foreach (DictionaryEntry e in dict)
                {
                    if (Convert.ToString(e.Key, CultureInfo.InvariantCulture) == idx)
                    {
                        return e.Value;
                    }
                }
                throw new Exception("key not found: " + idx);
            }
            if (o is IEnumerable en)
            {
                int i = int.Parse(idx, CultureInfo.InvariantCulture);
                foreach (object x in en)
                {
                    if (i-- == 0)
                    {
                        return x;
                    }
                }
            }
            throw new Exception("cannot index " + o.GetType().Name + " with [" + idx + "]");
        }

        private static object Walk(string path, int leave, out Type type, out string[] rest)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new Exception("missing p=<path>");
            }
            string[] parts = path.Split('.');
            type = FindType(parts, out int used);
            if (type == null)
            {
                throw new Exception("type not found at start of '" + path + "'");
            }
            object cur = null;
            int end = parts.Length - leave;
            for (int i = used; i < end; i++)
            {
                string seg = parts[i], idx = null;
                int b = seg.IndexOf('[');
                if (b >= 0)
                {
                    idx = seg.Substring(b + 1).TrimEnd(']');
                    seg = seg.Substring(0, b);
                }
                MemberInfo m = FindMember(type, seg);
                if (m == null)
                {
                    throw new Exception("member '" + seg + "' not found on " + type.FullName);
                }
                cur = m is FieldInfo f ? f.GetValue(f.IsStatic ? null : cur) : ((PropertyInfo)m).GetValue(cur, null);
                if (cur != null && idx != null)
                {
                    cur = Index(cur, idx);
                }
                if (cur == null)
                {
                    if (i < end - 1)
                    {
                        throw new Exception("'" + seg + "' is null");
                    }
                    type = typeof(object);
                    break;
                }
                type = cur.GetType();
            }
            rest = parts.Skip(end).ToArray();
            return cur;
        }

        public static string Format(object v)
        {
            if (v == null)
            {
                return "null";
            }
            if (v is UnityEngine.Object uo && uo == null)
            {
                return "null (destroyed)";
            }
            if (v is string s)
            {
                return s;
            }
            if (v is IFormattable fm)
            {
                return fm.ToString(null, CultureInfo.InvariantCulture);
            }
            if (v is IEnumerable en)
            {
                StringBuilder sb = new StringBuilder();
                int n = 0;
                foreach (object x in en)
                {
                    if (n < 50)
                    {
                        sb.Append(n == 0 ? "" : " | ").Append(x == null ? "null" : Convert.ToString(x, CultureInfo.InvariantCulture));
                    }
                    n++;
                }
                return "(" + v.GetType().Name + ", " + n + " items) " + sb;
            }
            return v.ToString();
        }

        private static object ConvertTo(string v, Type t)
        {
            if (t == typeof(string))
            {
                return v;
            }
            if (t.IsEnum)
            {
                return Enum.Parse(t, v, true);
            }
            if (t == typeof(bool))
            {
                return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            if (t == typeof(Tag))
            {
                return new Tag(v);
            }
            if (t == typeof(HashedString))
            {
                return new HashedString(v);
            }
            return Convert.ChangeType(v, Nullable.GetUnderlyingType(t) ?? t, CultureInfo.InvariantCulture);
        }

        public static string Get(string path)
        {
            return Format(Walk(path, 0, out _, out _));
        }

        public static string Set(string path, string value)
        {
            object owner = Walk(path, 1, out Type t, out string[] rest);
            MemberInfo m = FindMember(t, rest[0]);
            if (m == null)
            {
                throw new Exception("member '" + rest[0] + "' not found on " + t.FullName);
            }
            if (m is FieldInfo f)
            {
                f.SetValue(f.IsStatic ? null : owner, ConvertTo(value, f.FieldType));
            }
            else
            {
                PropertyInfo p = (PropertyInfo)m;
                p.SetValue(owner, ConvertTo(value, p.PropertyType), null);
            }
            return "ok " + path + " = " + Get(path);
        }

        public static string Call(string path, string args)
        {
            object owner = Walk(path, 1, out Type t, out string[] rest);
            string[] a = string.IsNullOrEmpty(args) ? new string[0] : args.Split(',');
            foreach (MethodInfo mi in t.GetMethods(All).Where(x => x.Name == rest[0] && x.GetParameters().Length == a.Length))
            {
                object[] conv = new object[a.Length];
                try
                {
                    ParameterInfo[] ps = mi.GetParameters();
                    for (int i = 0; i < a.Length; i++)
                    {
                        conv[i] = ConvertTo(a[i], ps[i].ParameterType);
                    }
                }
                catch
                {
                    continue;
                }
                try
                {
                    object r = mi.Invoke(mi.IsStatic ? null : owner, conv);
                    return "ok " + (mi.ReturnType == typeof(void) ? "(void)" : Format(r));
                }
                catch (TargetInvocationException e)
                {
                    return "ERR threw " + e.InnerException;
                }
            }
            return "ERR no overload of '" + rest[0] + "' on " + t.FullName + " takes " + a.Length + " convertible argument(s)";
        }
    }
}
