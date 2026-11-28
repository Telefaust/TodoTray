// TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TodoTray
{
    /// Минимальный JSON: объекты -> Dictionary<string,object>, массивы -> List<object>,
    /// числа -> double, строки, bool, null.
    static class Json
    {
        public static object Parse(string s)
        {
            var p = new Parser(s);
            p.Ws();
            var v = p.Value();
            p.Ws();
            if (p.Pos != s.Length) throw new FormatException("Лишние данные после JSON (позиция " + p.Pos + ")");
            return v;
        }

        sealed class Parser
        {
            readonly string s;
            public int Pos;
            public Parser(string s) { this.s = s; }

            Exception Err(string m) { return new FormatException(m + " (позиция " + Pos + ")"); }

            public void Ws() { while (Pos < s.Length && char.IsWhiteSpace(s[Pos])) Pos++; }

            public object Value()
            {
                if (Pos >= s.Length) throw Err("Неожиданный конец данных");
                switch (s[Pos])
                {
                    case '{': return Obj();
                    case '[': return Arr();
                    case '"': return Str();
                    case 't': Lit("true"); return true;
                    case 'f': Lit("false"); return false;
                    case 'n': Lit("null"); return null;
                    default: return Num();
                }
            }

            void Lit(string w)
            {
                if (Pos + w.Length > s.Length || string.CompareOrdinal(s, Pos, w, 0, w.Length) != 0) throw Err("Ожидалось " + w);
                Pos += w.Length;
            }

            void Expect(char c)
            {
                if (Pos >= s.Length || s[Pos] != c) throw Err("Ожидался символ '" + c + "'");
                Pos++;
            }

            Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>();
                Pos++;
                Ws();
                if (Pos < s.Length && s[Pos] == '}') { Pos++; return d; }
                while (true)
                {
                    Ws();
                    if (Pos >= s.Length || s[Pos] != '"') throw Err("Ожидался ключ");
                    var k = Str();
                    Ws(); Expect(':'); Ws();
                    d[k] = Value();
                    Ws();
                    if (Pos < s.Length && s[Pos] == ',') { Pos++; continue; }
                    Expect('}');
                    return d;
                }
            }

            List<object> Arr()
            {
                var a = new List<object>();
                Pos++;
                Ws();
                if (Pos < s.Length && s[Pos] == ']') { Pos++; return a; }
                while (true)
                {
                    Ws();
                    a.Add(Value());
                    Ws();
                    if (Pos < s.Length && s[Pos] == ',') { Pos++; continue; }
                    Expect(']');
                    return a;
                }
            }

            string Str()
            {
                Pos++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (Pos >= s.Length) throw Err("Незакрытая строка");
                    char c = s[Pos++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (Pos >= s.Length) throw Err("Незакрытая строка");
                    char e = s[Pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (Pos + 4 > s.Length) throw Err("Неверная escape-последовательность");
                            sb.Append((char)Convert.ToInt32(s.Substring(Pos, 4), 16));
                            Pos += 4;
                            break;
                        default: throw Err("Неверная escape-последовательность");
                    }
                }
            }

            object Num()
            {
                int st = Pos;
                while (Pos < s.Length && "+-0123456789.eE".IndexOf(s[Pos]) >= 0) Pos++;
                if (st == Pos) throw Err("Неожиданный символ '" + s[Pos] + "'");
                double d;
                if (!double.TryParse(s.Substring(st, Pos - st), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    throw Err("Неверное число");
                return d;
            }
        }

        public static string Write(object v)
        {
            var sb = new StringBuilder();
            W(sb, v, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void Indent(StringBuilder sb, int n) { sb.Append(' ', n * 2); }

        static void W(StringBuilder sb, object v, int ind)
        {
            if (v == null) { sb.Append("null"); return; }
            var str = v as string;
            if (str != null) { Q(sb, str); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is int || v is long || v is double)
            {
                sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                return;
            }
            var dict = v as IDictionary<string, object>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                int n = 0;
                foreach (var kv in dict)
                {
                    Indent(sb, ind + 1);
                    Q(sb, kv.Key);
                    sb.Append(": ");
                    W(sb, kv.Value, ind + 1);
                    if (++n < dict.Count) sb.Append(',');
                    sb.Append('\n');
                }
                Indent(sb, ind);
                sb.Append('}');
                return;
            }
            var list = v as IEnumerable;
            if (list != null)
            {
                var items = new List<object>();
                foreach (var x in list) items.Add(x);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    Indent(sb, ind + 1);
                    W(sb, items[i], ind + 1);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                Indent(sb, ind);
                sb.Append(']');
                return;
            }
            throw new ArgumentException("Тип не поддерживается JSON: " + v.GetType());
        }

        static void Q(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
