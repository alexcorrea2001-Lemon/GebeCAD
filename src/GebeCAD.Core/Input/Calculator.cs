using System.Globalization;

namespace GebeCAD.Core.Input;

/// <summary>
/// Calculadora de los campos numéricos: números con coma o punto decimal, + − * / × ÷ y paréntesis
/// (por ejemplo «12,5+3» o «(40-2)/4»). Un «%» al final indica porcentaje. Sin variables ni funciones.
/// </summary>
public static class Calculator
{
    public const int MaxLength = 200;
    private const int MaxDepth = 20;

    public static bool TryEvaluate(string? text, out double value, out bool percent)
    {
        value = 0;
        percent = false;
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return false;
        var t = text.Trim();
        if (t.EndsWith('%'))
        {
            percent = true;
            t = t[..^1];
        }
        var parser = new Parser(t);
        if (!parser.TryExpression(0, out var result) || !parser.AtEnd || !double.IsFinite(result))
        {
            percent = false;
            return false;
        }
        value = result;
        return true;
    }

    private sealed class Parser(string text)
    {
        private int pos;

        public bool AtEnd
        {
            get
            {
                SkipSpaces();
                return pos == text.Length;
            }
        }

        public bool TryExpression(int depth, out double value)
        {
            if (!TryTerm(depth, out value)) return false;
            while (true)
            {
                var op = Peek();
                if (op is not ('+' or '-' or '−')) return true;
                pos++;
                if (!TryTerm(depth, out var right)) return false;
                value = op == '+' ? value + right : value - right;
            }
        }

        private bool TryTerm(int depth, out double value)
        {
            if (!TryFactor(depth, out value)) return false;
            while (true)
            {
                var op = Peek();
                if (op is not ('*' or '/' or '×' or '÷')) return true;
                pos++;
                if (!TryFactor(depth, out var right)) return false;
                if (op is '/' or '÷')
                {
                    if (right == 0) return false;
                    value /= right;
                }
                else value *= right;
                if (!double.IsFinite(value)) return false;
            }
        }

        private bool TryFactor(int depth, out double value)
        {
            value = 0;
            var c = Peek();
            if (c is '-' or '−' or '+')
            {
                pos++;
                if (!TryFactor(depth, out var inner)) return false;
                value = c == '+' ? inner : -inner;
                return true;
            }
            if (c == '(')
            {
                if (depth >= MaxDepth) return false;
                pos++;
                if (!TryExpression(depth + 1, out value) || Peek() != ')') return false;
                pos++;
                return true;
            }
            return TryNumber(out value);
        }

        private bool TryNumber(out double value)
        {
            value = 0;
            SkipSpaces();
            var start = pos;
            var separators = 0;
            while (pos < text.Length && (char.IsAsciiDigit(text[pos]) || text[pos] is ',' or '.'))
            {
                if (text[pos] is ',' or '.') separators++;
                pos++;
            }
            var token = text[start..pos];
            if (token.Length == 0 || separators > 1 || !token.Any(char.IsAsciiDigit)) return false;
            return double.TryParse(token.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        private char Peek()
        {
            SkipSpaces();
            return pos < text.Length ? text[pos] : '\0';
        }

        private void SkipSpaces()
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
        }
    }
}
