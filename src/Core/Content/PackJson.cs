using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Hxls.Content
{
    internal sealed class PackError : Exception
    {
        public string Code { get; }
        public string FieldPath { get; }

        public PackError(string code, string path, string message) : base(message)
        {
            Code = code;
            FieldPath = string.IsNullOrEmpty(path) ? "$" : path;
        }
    }

    // JsonTextReader also accepts JavaScript syntax and replaces lone escaped surrogates.
    // Read only the bounded JSON subset used by packs, retaining exact keys and integer tokens.
    internal sealed class PackJson
    {
        private const int MaxBytes = 65536, MaxDepth = 16;
        private static readonly Regex Number = new Regex(@"\G-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?");
        private readonly string text;
        private int offset;
        private readonly List<string> path = new List<string>();
        private string Path => string.Concat(path);
        private char Next => offset < text.Length ? text[offset] : '\0';

        private PackJson(string text) => this.text = text;

        public static JObject Read(string text, out byte[] bytes)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxBytes) throw SizeError();
            if (text[0] == '\ufeff') throw new PackError("InvalidEncoding", "$", "UTF-8 BOM is not allowed.");
            try { bytes = new UTF8Encoding(false, true).GetBytes(text); }
            catch (EncoderFallbackException)
            {
                throw new PackError("InvalidEncoding", "$", "Expected valid UTF-8 text.");
            }
            if (bytes.Length > MaxBytes) throw SizeError();

            var reader = new PackJson(text);
            var root = reader.Value(0);
            reader.Space();
            if (reader.offset != text.Length) throw reader.Syntax();
            return root as JObject ?? throw new PackError("InvalidType", "$", "Expected a package object.");
        }

        private static PackError SizeError() => new PackError("InvalidSize", "$", $"Expected 1..{MaxBytes} bytes.");
        private PackError Syntax() => new PackError("InvalidJson", Path, $"Invalid JSON at character {offset}.");

        private void Space()
        {
            while (Next is ' ' or '\t' or '\r' or '\n') offset++;
        }

        private bool Take(char c)
        {
            if (Next != c) return false;
            offset++;
            return true;
        }

        private JToken Value(int depth)
        {
            Space();
            if (depth >= MaxDepth && (Next == '{' || Next == '['))
                throw new PackError("DepthLimit", Path, $"Maximum depth is {MaxDepth}.");
            if (Take('{'))
            {
                var obj = new JObject();
                Space();
                if (Take('}')) return obj;
                do
                {
                    Space();
                    string key = String();
                    path.Add(depth == 0 ? key : "." + key);
                    if (obj.ContainsKey(key)) throw new PackError("DuplicateField", Path, "Duplicate field.");
                    Space();
                    if (!Take(':')) throw Syntax();
                    obj.Add(key, Value(depth + 1));
                    path.RemoveAt(path.Count - 1);
                    Space();
                } while (Take(','));
                if (!Take('}')) throw Syntax();
                return obj;
            }
            if (Take('['))
            {
                var array = new JArray();
                Space();
                if (Take(']')) return array;
                do
                {
                    path.Add($"[{array.Count}]");
                    array.Add(Value(depth + 1));
                    path.RemoveAt(path.Count - 1);
                    Space();
                } while (Take(','));
                if (!Take(']')) throw Syntax();
                return array;
            }
            if (Next == '"') return new JValue(String());
            if (Next is 't' or 'f' or 'n')
            {
                string literal = Next == 't' ? "true" : Next == 'f' ? "false" : "null";
                if (string.CompareOrdinal(text, offset, literal, 0, literal.Length) != 0) throw Syntax();
                offset += literal.Length;
                return literal == "null" ? JValue.CreateNull() : new JValue(literal == "true");
            }

            // Preserve a syntactically valid provider's id even when it contains an
            // unsupported number. No field accepts a raw token or a null.
            var number = Number.Match(text, offset);
            if (!number.Success) throw Syntax();
            offset += number.Length;
            return int.TryParse(number.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
                ? new JValue(value) : new JRaw(number.Value);
        }

        private string String()
        {
            if (!Take('"')) throw Syntax();
            var value = new StringBuilder();
            while (!Take('"'))
            {
                if (Next < ' ') throw Syntax();
                char c = text[offset++];
                if (c == '\\')
                {
                    if (offset == text.Length) throw Syntax();
                    char escape = text[offset++];
                    c = escape switch
                    {
                        '"' or '\\' or '/' => escape,
                        'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t',
                        'u' => HexChar(),
                        _ => throw Syntax()
                    };
                }
                value.Append(c);
            }
            return value.ToString();
        }

        private char HexChar()
        {
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                char c = Next;
                int digit = c switch
                {
                    >= '0' and <= '9' => c - '0',
                    >= 'a' and <= 'f' => c - 'a' + 10,
                    >= 'A' and <= 'F' => c - 'A' + 10,
                    _ => throw Syntax()
                };
                value = value * 16 + digit;
                offset++;
            }
            return (char)value;
        }
    }
}
