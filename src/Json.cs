// 아주 작은 JSON 읽기·쓰기 (MCP 메시지와 Claude 설정 파일용). C# 5, 바깥 라이브러리 없음.
// 값은 Dictionary<string, object> · List<object> · string · bool · null · 숫자(JNum)로 다룬다.
// 숫자는 원래 글자를 그대로 들고 있다가 다시 쓸 때 그대로 내보내서, 설정 파일을 고쳐 써도 다른 값이 바뀌지 않는다.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WeZoom
{
    public sealed class JNum
    {
        public readonly string Raw;
        public JNum(string raw) { Raw = raw; }
        public double Value { get { return double.Parse(Raw, NumberStyles.Float, CultureInfo.InvariantCulture); } }
        public override string ToString() { return Raw; }
    }

    public class JsonException : Exception
    {
        public JsonException(string m) : base(m) { }
    }

    public static class Json
    {
        // ---------------- 읽기 ----------------

        public static object Parse(string text)
        {
            int i = 0;
            Skip(text, ref i);
            object v = Value(text, ref i, 0);
            Skip(text, ref i);
            if (i != text.Length) throw new JsonException("JSON 끝 뒤에 글자가 더 있어요 (" + i + ")");
            return v;
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static object Value(string s, ref int i, int depth)
        {
            if (depth > 64) throw new JsonException("JSON이 너무 깊어요");
            if (i >= s.Length) throw new JsonException("JSON이 중간에 끝났어요");
            char c = s[i];
            if (c == '{')
            {
                i++;
                Dictionary<string, object> o = new Dictionary<string, object>();
                Skip(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    Skip(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new JsonException("키가 와야 해요 (" + i + ")");
                    string k = Str(s, ref i);
                    Skip(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new JsonException("':'가 와야 해요 (" + i + ")");
                    i++;
                    Skip(s, ref i);
                    o[k] = Value(s, ref i, depth + 1);
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    throw new JsonException("',' 또는 '}'가 와야 해요 (" + i + ")");
                }
            }
            if (c == '[')
            {
                i++;
                List<object> a = new List<object>();
                Skip(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    Skip(s, ref i);
                    a.Add(Value(s, ref i, depth + 1));
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new JsonException("',' 또는 ']'가 와야 해요 (" + i + ")");
                }
            }
            if (c == '"') return Str(s, ref i);
            if (Lit(s, ref i, "true")) return true;
            if (Lit(s, ref i, "false")) return false;
            if (Lit(s, ref i, "null")) return null;
            int st = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
            if (i == st) throw new JsonException("알 수 없는 글자 '" + c + "' (" + i + ")");
            string raw = s.Substring(st, i - st);
            double d;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) throw new JsonException("숫자가 아니에요: " + raw);
            return new JNum(raw);
        }

        static bool Lit(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static string Str(string s, ref int i)
        {
            i++;   // 여는 따옴표
            StringBuilder b = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new JsonException("글자가 닫히지 않았어요");
                char c = s[i++];
                if (c == '"') return b.ToString();
                if (c != '\\') { b.Append(c); continue; }
                if (i >= s.Length) throw new JsonException("글자가 닫히지 않았어요");
                char e = s[i++];
                switch (e)
                {
                    case '"': b.Append('"'); break;
                    case '\\': b.Append('\\'); break;
                    case '/': b.Append('/'); break;
                    case 'b': b.Append('\b'); break;
                    case 'f': b.Append('\f'); break;
                    case 'n': b.Append('\n'); break;
                    case 'r': b.Append('\r'); break;
                    case 't': b.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new JsonException("\\u 뒤가 모자라요");
                        b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new JsonException("알 수 없는 \\" + e);
                }
            }
        }

        // ---------------- 쓰기 ----------------

        public static string Write(object v) { return Write(v, false); }

        public static string Write(object v, bool pretty)
        {
            StringBuilder b = new StringBuilder();
            Put(b, v, pretty, 0);
            return b.ToString();
        }

        static void Indent(StringBuilder b, int n) { b.Append('\n'); b.Append(' ', n * 2); }

        static void Put(StringBuilder b, object v, bool pretty, int level)
        {
            if (v == null) { b.Append("null"); return; }
            string s = v as string;
            if (s != null) { Quote(b, s); return; }
            if (v is bool) { b.Append((bool)v ? "true" : "false"); return; }
            JNum jn = v as JNum;
            if (jn != null) { b.Append(jn.Raw); return; }
            if (v is double || v is float)
            {
                double d = Convert.ToDouble(v);
                if (double.IsNaN(d) || double.IsInfinity(d)) { b.Append("null"); return; }
                b.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (v is int || v is long || v is short || v is byte || v is uint || v is ulong) { b.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
            Dictionary<string, object> o = v as Dictionary<string, object>;
            if (o != null)
            {
                if (o.Count == 0) { b.Append("{}"); return; }
                b.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in o)
                {
                    if (!first) b.Append(',');
                    first = false;
                    if (pretty) Indent(b, level + 1);
                    Quote(b, kv.Key);
                    b.Append(pretty ? ": " : ":");
                    Put(b, kv.Value, pretty, level + 1);
                }
                if (pretty) Indent(b, level);
                b.Append('}');
                return;
            }
            System.Collections.IEnumerable list = v as System.Collections.IEnumerable;
            if (list != null)
            {
                List<object> items = new List<object>();
                foreach (object x in list) items.Add(x);
                if (items.Count == 0) { b.Append("[]"); return; }
                b.Append('[');
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) b.Append(',');
                    if (pretty) Indent(b, level + 1);
                    Put(b, items[i], pretty, level + 1);
                }
                if (pretty) Indent(b, level);
                b.Append(']');
                return;
            }
            throw new JsonException("JSON으로 쓸 수 없는 값: " + v.GetType().Name);
        }

        static void Quote(StringBuilder b, string s)
        {
            b.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    case '\b': b.Append("\\b"); break;
                    case '\f': b.Append("\\f"); break;
                    default:
                        if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4"));
                        else b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }

        // ---------------- 꺼내기 도우미 ----------------

        public static Dictionary<string, object> Obj(object v) { return v as Dictionary<string, object>; }
        public static List<object> Arr(object v) { return v as List<object>; }

        public static object Get(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v : null;
        }

        public static string Str(Dictionary<string, object> o, string key) { return Get(o, key) as string; }

        // 숫자 하나를 받는다. 없으면 false, 숫자가 아니면 bad에 true.
        public static bool Num(Dictionary<string, object> o, string key, out double d, out bool bad)
        {
            d = 0; bad = false;
            object v = Get(o, key);
            if (v == null) return false;
            JNum n = v as JNum;
            if (n != null) { d = n.Value; if (double.IsNaN(d) || double.IsInfinity(d)) bad = true; return !bad; }
            string s = v as string;   // "100"처럼 글자로 와도 받는다
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return true;
            bad = true;
            return false;
        }

        public static bool Bool(Dictionary<string, object> o, string key, bool def)
        {
            object v = Get(o, key);
            if (v is bool) return (bool)v;
            return def;
        }
    }
}
