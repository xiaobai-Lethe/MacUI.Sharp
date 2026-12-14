using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Pure-C# W3C SVG path <c>d</c>-attribute parser converting standard vector path commands
/// (<c>M/m</c>, <c>L/l</c>, <c>H/h</c>, <c>V/v</c>, <c>C/c</c>, <c>S/s</c>, <c>Q/q</c>, <c>T/t</c>, <c>A/a</c>, <c>Z/z</c>)
/// into backend-agnostic <see cref="MacVectorPath"/> geometries.
/// </summary>
public static class MacSvgPathParser
{
    /// <summary>
    /// Parses an SVG path data string (<c>d</c> attribute) into a <see cref="MacVectorPath"/>.
    /// Supports comma/whitespace separators, compact negative numbers, chained decimals,
    /// scientific notation, compact arc flags, and full elliptical arc to cubic Bezier conversion.
    /// </summary>
    public static MacVectorPath Parse(string? pathData)
    {
        var path = new MacVectorPath();
        if (string.IsNullOrWhiteSpace(pathData))
            return path;

        var scanner = new PathScanner(pathData!);
        float curX = 0f;
        float curY = 0f;
        float startX = 0f;
        float startY = 0f;
        float lastCubicCtrlX = 0f;
        float lastCubicCtrlY = 0f;
        float lastQuadCtrlX = 0f;
        float lastQuadCtrlY = 0f;
        char prevCommand = '\0';
        char activeCommand = '\0';

        while (scanner.SkipSeparators())
        {
            int outerBefore = scanner.Position;
            char peek = scanner.Current;
            if (IsCommandLetter(peek))
            {
                activeCommand = peek;
                scanner.Advance();
            }
            else if (activeCommand == '\0')
            {
                // Skip unexpected leading token gracefully
                scanner.Advance();
                continue;
            }

            switch (activeCommand)
            {
                case 'M':
                case 'm':
                {
                    bool relative = activeCommand == 'm';
                    bool firstPair = true;
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x) || !scanner.TryReadFloat(out float y))
                            break;

                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        if (firstPair)
                        {
                            path.MoveTo(nx, ny);
                            startX = nx;
                            startY = ny;
                            firstPair = false;
                            prevCommand = activeCommand;
                        }
                        else
                        {
                            path.LineTo(nx, ny);
                            prevCommand = relative ? 'l' : 'L';
                        }

                        curX = nx;
                        curY = ny;
                        if (scanner.Position == before) break;
                    }
                    // Subsequent implicit pairs on next loop iteration behave as LineTo
                    activeCommand = relative ? 'l' : 'L';
                    break;
                }

                case 'L':
                case 'l':
                {
                    bool relative = activeCommand == 'l';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x) || !scanner.TryReadFloat(out float y))
                            break;

                        curX = relative ? curX + x : x;
                        curY = relative ? curY + y : y;
                        path.LineTo(curX, curY);
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'H':
                case 'h':
                {
                    bool relative = activeCommand == 'h';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x))
                            break;

                        curX = relative ? curX + x : x;
                        path.LineTo(curX, curY);
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'V':
                case 'v':
                {
                    bool relative = activeCommand == 'v';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float y))
                            break;

                        curY = relative ? curY + y : y;
                        path.LineTo(curX, curY);
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'C':
                case 'c':
                {
                    bool relative = activeCommand == 'c';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x1) ||
                            !scanner.TryReadFloat(out float y1) ||
                            !scanner.TryReadFloat(out float x2) ||
                            !scanner.TryReadFloat(out float y2) ||
                            !scanner.TryReadFloat(out float x) ||
                            !scanner.TryReadFloat(out float y))
                        {
                            break;
                        }

                        float cx1 = relative ? curX + x1 : x1;
                        float cy1 = relative ? curY + y1 : y1;
                        float cx2 = relative ? curX + x2 : x2;
                        float cy2 = relative ? curY + y2 : y2;
                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        path.CubicTo(cx1, cy1, cx2, cy2, nx, ny);
                        lastCubicCtrlX = cx2;
                        lastCubicCtrlY = cy2;
                        curX = nx;
                        curY = ny;
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'S':
                case 's':
                {
                    bool relative = activeCommand == 's';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x2) ||
                            !scanner.TryReadFloat(out float y2) ||
                            !scanner.TryReadFloat(out float x) ||
                            !scanner.TryReadFloat(out float y))
                        {
                            break;
                        }

                        bool reflect = prevCommand == 'C' || prevCommand == 'c' || prevCommand == 'S' || prevCommand == 's';
                        float cx1 = reflect ? (2f * curX - lastCubicCtrlX) : curX;
                        float cy1 = reflect ? (2f * curY - lastCubicCtrlY) : curY;
                        float cx2 = relative ? curX + x2 : x2;
                        float cy2 = relative ? curY + y2 : y2;
                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        path.CubicTo(cx1, cy1, cx2, cy2, nx, ny);
                        lastCubicCtrlX = cx2;
                        lastCubicCtrlY = cy2;
                        curX = nx;
                        curY = ny;
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'Q':
                case 'q':
                {
                    bool relative = activeCommand == 'q';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x1) ||
                            !scanner.TryReadFloat(out float y1) ||
                            !scanner.TryReadFloat(out float x) ||
                            !scanner.TryReadFloat(out float y))
                        {
                            break;
                        }

                        float qx = relative ? curX + x1 : x1;
                        float qy = relative ? curY + y1 : y1;
                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        path.QuadTo(qx, qy, nx, ny);
                        lastQuadCtrlX = qx;
                        lastQuadCtrlY = qy;
                        curX = nx;
                        curY = ny;
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'T':
                case 't':
                {
                    bool relative = activeCommand == 't';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float x) || !scanner.TryReadFloat(out float y))
                            break;

                        bool reflect = prevCommand == 'Q' || prevCommand == 'q' || prevCommand == 'T' || prevCommand == 't';
                        float qx = reflect ? (2f * curX - lastQuadCtrlX) : curX;
                        float qy = reflect ? (2f * curY - lastQuadCtrlY) : curY;
                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        path.QuadTo(qx, qy, nx, ny);
                        lastQuadCtrlX = qx;
                        lastQuadCtrlY = qy;
                        curX = nx;
                        curY = ny;
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'A':
                case 'a':
                {
                    bool relative = activeCommand == 'a';
                    while (scanner.HasMoreNumbers())
                    {
                        int before = scanner.Position;
                        if (!scanner.TryReadFloat(out float rx) ||
                            !scanner.TryReadFloat(out float ry) ||
                            !scanner.TryReadFloat(out float xAxisRotation) ||
                            !scanner.TryReadFlag(out bool largeArc) ||
                            !scanner.TryReadFlag(out bool sweep) ||
                            !scanner.TryReadFloat(out float x) ||
                            !scanner.TryReadFloat(out float y))
                        {
                            break;
                        }

                        float nx = relative ? curX + x : x;
                        float ny = relative ? curY + y : y;

                        AppendEllipticalArc(path, curX, curY, rx, ry, xAxisRotation, largeArc, sweep, nx, ny);
                        curX = nx;
                        curY = ny;
                        prevCommand = activeCommand;
                        if (scanner.Position == before) break;
                    }
                    break;
                }

                case 'Z':
                case 'z':
                    path.Close();
                    curX = startX;
                    curY = startY;
                    prevCommand = activeCommand;
                    activeCommand = '\0';
                    break;

                default:
                    activeCommand = '\0';
                    break;
            }

            if (scanner.Position == outerBefore)
                scanner.Advance();
        }

        return path;
    }

    /// <summary>
    /// Converts a W3C SVG elliptical arc segment from (<paramref name="x1"/>, <paramref name="y1"/>)
    /// to (<paramref name="x2"/>, <paramref name="y2"/>) into cubic Bezier curves per SVG 1.1 Appendix F.6.5/F.6.6.
    /// </summary>
    private static void AppendEllipticalArc(
        MacVectorPath path,
        double x1,
        double y1,
        double rxIn,
        double ryIn,
        double xAxisRotationDeg,
        bool largeArcFlag,
        bool sweepFlag,
        double x2,
        double y2)
    {
        if (Math.Abs(x1 - x2) < 1e-6 && Math.Abs(y1 - y2) < 1e-6)
            return;

        double rx = Math.Abs(rxIn);
        double ry = Math.Abs(ryIn);
        if (rx < 1e-6 || ry < 1e-6)
        {
            path.LineTo((float)x2, (float)y2);
            return;
        }

        double phi = xAxisRotationDeg * (Math.PI / 180.0);
        double cosPhi = Math.Cos(phi);
        double sinPhi = Math.Sin(phi);

        // Step 1: Compute (x1', y1')
        double dx2 = (x1 - x2) * 0.5;
        double dy2 = (y1 - y2) * 0.5;
        double x1p = cosPhi * dx2 + sinPhi * dy2;
        double y1p = -sinPhi * dx2 + cosPhi * dy2;

        // Ensure radii are large enough (F.6.6.3)
        double rxSq = rx * rx;
        double rySq = ry * ry;
        double x1pSq = x1p * x1p;
        double y1pSq = y1p * y1p;
        double lambda = x1pSq / rxSq + y1pSq / rySq;
        if (lambda > 1.0)
        {
            double scale = Math.Sqrt(lambda);
            rx *= scale;
            ry *= scale;
            rxSq = rx * rx;
            rySq = ry * ry;
        }

        // Step 2: Compute (cx', cy')
        double numerator = rxSq * rySq - rxSq * y1pSq - rySq * x1pSq;
        double denominator = rxSq * y1pSq + rySq * x1pSq;
        double radicand = denominator > 1e-12 ? Math.Max(0.0, numerator / denominator) : 0.0;
        double coef = (largeArcFlag == sweepFlag ? -1.0 : 1.0) * Math.Sqrt(radicand);
        double cxp = coef * (rx * y1p / ry);
        double cyp = coef * -(ry * x1p / rx);

        // Step 3: Compute (cx, cy) from (cx', cy')
        double cx = cosPhi * cxp - sinPhi * cyp + (x1 + x2) * 0.5;
        double cy = sinPhi * cxp + cosPhi * cyp + (y1 + y2) * 0.5;

        // Step 4: Compute theta1 and deltaTheta
        double ux = (x1p - cxp) / rx;
        double uy = (y1p - cyp) / ry;
        double vx = (-x1p - cxp) / rx;
        double vy = (-y1p - cyp) / ry;

        double theta1 = VectorAngle(1.0, 0.0, ux, uy);
        double deltaTheta = VectorAngle(ux, uy, vx, vy);

        if (!sweepFlag && deltaTheta > 0.0)
            deltaTheta -= 2.0 * Math.PI;
        else if (sweepFlag && deltaTheta < 0.0)
            deltaTheta += 2.0 * Math.PI;

        int segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(deltaTheta) / (Math.PI * 0.5)));
        double segDelta = deltaTheta / segments;
        double alpha = (4.0 / 3.0) * Math.Tan(segDelta * 0.25);

        double MapX(double px, double py) => cx + cosPhi * (rx * px) - sinPhi * (ry * py);
        double MapY(double px, double py) => cy + sinPhi * (rx * px) + cosPhi * (ry * py);

        double t1 = theta1;
        for (int s = 0; s < segments; s++)
        {
            double t2 = t1 + segDelta;
            double cos1 = Math.Cos(t1);
            double sin1 = Math.Sin(t1);
            double cos2 = Math.Cos(t2);
            double sin2 = Math.Sin(t2);

            double c1x = cos1 - alpha * sin1;
            double c1y = sin1 + alpha * cos1;
            double c2x = cos2 + alpha * sin2;
            double c2y = sin2 - alpha * cos2;

            float endX = s == segments - 1 ? (float)x2 : (float)MapX(cos2, sin2);
            float endY = s == segments - 1 ? (float)y2 : (float)MapY(cos2, sin2);

            path.CubicTo(
                (float)MapX(c1x, c1y),
                (float)MapY(c1x, c1y),
                (float)MapX(c2x, c2y),
                (float)MapY(c2x, c2y),
                endX,
                endY);

            t1 = t2;
        }
    }

    private static double VectorAngle(double ux, double uy, double vx, double vy)
    {
        double dot = ux * vx + uy * vy;
        double mag = Math.Sqrt((ux * ux + uy * uy) * (vx * vx + vy * vy));
        if (mag < 1e-12)
            return 0.0;

        double cos = MathHelper.Clamp(dot / mag, -1.0, 1.0);
        double angle = Math.Acos(cos);
        return (ux * vy - uy * vx) < 0.0 ? -angle : angle;
    }

    private static bool IsCommandLetter(char c) =>
        c == 'M' || c == 'm' ||
        c == 'L' || c == 'l' ||
        c == 'H' || c == 'h' ||
        c == 'V' || c == 'v' ||
        c == 'C' || c == 'c' ||
        c == 'S' || c == 's' ||
        c == 'Q' || c == 'q' ||
        c == 'T' || c == 't' ||
        c == 'A' || c == 'a' ||
        c == 'Z' || c == 'z';

    private struct PathScanner
    {
        private readonly string _src;
        private int _pos;

        public PathScanner(string source)
        {
            _src = source;
            _pos = 0;
        }

        public int Position => _pos;

        public char Current => _pos < _src.Length ? _src[_pos] : '\0';

        public void Advance()
        {
            if (_pos < _src.Length)
                _pos++;
        }

        public bool SkipSeparators()
        {
            while (_pos < _src.Length)
            {
                char c = _src[_pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == ',')
                    _pos++;
                else
                    break;
            }
            return _pos < _src.Length;
        }

        public bool HasMoreNumbers()
        {
            if (!SkipSeparators())
                return false;

            char c = _src[_pos];
            return (c >= '0' && c <= '9') || c == '.' || c == '+' || c == '-';
        }

        public bool TryReadFlag(out bool flag)
        {
            flag = false;
            if (!SkipSeparators())
                return false;

            char c = _src[_pos];
            if (c == '0')
            {
                _pos++;
                flag = false;
                return true;
            }
            if (c == '1')
            {
                _pos++;
                flag = true;
                return true;
            }

            return false;
        }

        public bool TryReadFloat(out float value)
        {
            value = 0f;
            if (!SkipSeparators())
                return false;

            int start = _pos;
            int len = _src.Length;

            if (_pos < len && (_src[_pos] == '+' || _src[_pos] == '-'))
                _pos++;

            bool hasDigits = false;
            while (_pos < len && _src[_pos] >= '0' && _src[_pos] <= '9')
            {
                hasDigits = true;
                _pos++;
            }

            if (_pos < len && _src[_pos] == '.')
            {
                _pos++;
                while (_pos < len && _src[_pos] >= '0' && _src[_pos] <= '9')
                {
                    hasDigits = true;
                    _pos++;
                }
            }

            if (!hasDigits)
            {
                _pos = start;
                return false;
            }

            // Optional scientific exponent e.g. 1e-3 or 2.5E+2
            if (_pos < len && (_src[_pos] == 'e' || _src[_pos] == 'E'))
            {
                int expMark = _pos;
                _pos++;
                if (_pos < len && (_src[_pos] == '+' || _src[_pos] == '-'))
                    _pos++;

                int expDigitsStart = _pos;
                while (_pos < len && _src[_pos] >= '0' && _src[_pos] <= '9')
                    _pos++;

                if (_pos == expDigitsStart)
                    _pos = expMark;
            }

            string token = _src.Substring(start, _pos - start);
            return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
    }
}

/// <summary>
/// Curated catalog of 26 crisp 24x24 SF-Symbols-inspired SVG vector path presets for <see cref="MacSvgIcon"/>.
/// </summary>
public static class MacSvgPresets
{
    public const string Sparkles = "M10.5 2.5Q11.3 9.7 18.5 10.5Q11.3 11.3 10.5 18.5Q9.7 11.3 2.5 10.5Q9.7 9.7 10.5 2.5ZM18.5 14.5Q18.9 17.6 21.8 18Q18.9 18.4 18.5 21.5Q18.1 18.4 15.2 18Q18.1 17.6 18.5 14.5Z";
    public const string Command = "M18 3a3 3 0 0 0-3 3v12a3 3 0 0 0 3 3 3 3 0 0 0 3-3 3 3 0 0 0-3-3H6a3 3 0 0 0-3 3 3 3 0 0 0 3 3 3 3 0 0 0 3-3V6a3 3 0 0 0-3-3 3 3 0 0 0-3 3 3 3 0 0 0 3 3h12a3 3 0 0 0 3-3 3 3 0 0 0-3-3Z";
    public const string Layers = "M12 3L21 8L12 13L3 8ZM3 12L12 17L21 12M3 16L12 21L21 16";
    public const string Cpu = "M6 4H18A2 2 0 0 1 20 6V18A2 2 0 0 1 18 20H6A2 2 0 0 1 4 18V6A2 2 0 0 1 6 4ZM9 9H15V15H9ZM9 1V4M15 1V4M9 20V23M15 20V23M1 9H4M1 15H4M20 9H23M20 15H23";
    public const string Globe = "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM2 12H22M12 2A14.5 14.5 0 0 1 16 12A14.5 14.5 0 0 1 12 22A14.5 14.5 0 0 1 8 12A14.5 14.5 0 0 1 12 2Z";
    public const string Shield = "M12 2.8L19.5 5.8V11.8C19.5 16.6 16.2 19.8 12 21.4C7.8 19.8 4.5 16.6 4.5 11.8V5.8Z";
    public const string Terminal = "M4 5H20A2 2 0 0 1 22 7V17A2 2 0 0 1 20 19H4A2 2 0 0 1 2 17V7A2 2 0 0 1 4 5ZM7 10L10.5 12.5L7 15M12 15H17";
    public const string Code = "M8 7L3 12L8 17M16 7L21 12L16 17M14 5L10 19";
    public const string Folder = "M3 7.2C3 5.8 4.1 4.8 5.5 4.8H9.2L11.3 7.2H18.5C19.9 7.2 21 8.3 21 9.7V17.5C21 18.9 19.9 20 18.5 20H5.5C4.1 20 3 18.9 3 17.5Z";
    public const string FileCode = "M6 3H14L19 8V19A2 2 0 0 1 17 21H7A2 2 0 0 1 5 19V5A2 2 0 0 1 6 3ZM14 3V8H19M10 12.5L8 14.5L10 16.5M14 12.5L16 14.5L14 16.5";
    public const string Palette = "M12 3C6.9 3 3 6.9 3 12C3 17.1 6.9 21 12 21C13.8 21 14.8 19.7 14.4 18.2C14.1 17.1 14.9 16 16.1 16H18.1C19.9 16 21 14.4 21 12.2C21 6.8 17.1 3 12 3ZM7.5 10.5A1 1 0 1 0 7.5 8.5A1 1 0 1 0 7.5 10.5ZM11.5 7.5A1 1 0 1 0 11.5 5.5A1 1 0 1 0 11.5 7.5ZM16 8.5A1 1 0 1 0 16 6.5A1 1 0 1 0 16 8.5Z";
    public const string Sliders = "M3 6H7M11 6H21M9 4A2 2 0 1 0 9 8A2 2 0 1 0 9 4ZM3 12H13.5M17.5 12H21M15.5 10A2 2 0 1 0 15.5 14A2 2 0 1 0 15.5 10ZM3 18H8.5M12.5 18H21M10.5 16A2 2 0 1 0 10.5 20A2 2 0 1 0 10.5 16Z";
    public const string Search = "M10.5 4A6.5 6.5 0 1 0 10.5 17A6.5 6.5 0 1 0 10.5 4ZM15.3 15.3L20.5 20.5";
    public const string Bell = "M18 9.5C18 6 15.3 3.5 12 3.5C8.7 3.5 6 6 6 9.5C6 14.5 4 16.5 3.5 17.5H20.5C20 16.5 18 14.5 18 9.5ZM9.8 19.6Q12 21.8 14.2 19.6";
    public const string Heart = "M12 20.5C12 20.5 4 15.2 4 9.2A4.5 4.5 0 0 1 12 6.4A4.5 4.5 0 0 1 20 9.2C20 15.2 12 20.5 12 20.5Z";
    public const string Star = "M12 2.8L14.9 8.7L21.4 9.6L16.7 14.2L17.8 20.7L12 17.6L6.2 20.7L7.3 14.2L2.6 9.6L9.1 8.7Z";
    public const string Bolt = "M13 2.5L4.5 13.5H11.5L10.5 21.5L19.5 10.5H12.5Z";
    public const string Cloud = "M7 18.5H17.5A4.2 4.2 0 0 0 18.4 10.2A5.8 5.8 0 0 0 7.2 8.4A4.6 4.6 0 0 0 7 18.5Z";
    public const string Lock = "M6 10.5H18A2 2 0 0 1 20 12.5V19A2 2 0 0 1 18 21H6A2 2 0 0 1 4 19V12.5A2 2 0 0 1 6 10.5ZM8 10.5V7A4 4 0 0 1 16 7V10.5";
    public const string Unlock = "M6 10.5H18A2 2 0 0 1 20 12.5V19A2 2 0 0 1 18 21H6A2 2 0 0 1 4 19V12.5A2 2 0 0 1 6 10.5ZM8 10.5V7A4 4 0 0 1 15.6 5.4";
    public const string Play = "M6.5 4.8L19.2 12L6.5 19.2Z";
    public const string Pause = "M6 4.5H10V19.5H6ZM14 4.5H18V19.5H14Z";
    public const string Camera = "M4 7.5H7.2L9 5H15L16.8 7.5H20A2 2 0 0 1 22 9.5V18A2 2 0 0 1 20 20H4A2 2 0 0 1 2 18V9.5A2 2 0 0 1 4 7.5ZM12 9.8A3.8 3.8 0 1 0 12 17.4A3.8 3.8 0 1 0 12 9.8Z";
    public const string Compass = "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM15.8 8.2L13.8 13.8L8.2 15.8L10.2 10.2Z";
    public const string Rocket = "M4.5 16.5C3 17.8 2.5 20.5 2.5 20.5C2.5 20.5 5.2 20 6.5 18.5C7.3 17.6 7.3 16.4 6.5 15.7C5.7 15 4.5 15.7 4.5 16.5ZM12 15L9 12C10.5 7.5 14.5 4.2 20.5 3.5C19.8 9.5 16.5 13.5 12 15ZM9 12L5.5 11.5L7.8 8.5M12 15L12.5 18.5L15.5 16.2";
    public const string CheckCircle = "M12 2.5A9.5 9.5 0 1 0 12 21.5A9.5 9.5 0 1 0 12 2.5ZM8.2 12.4L10.8 15L16 9.5";

    private static readonly Dictionary<string, string> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(Sparkles)] = Sparkles,
        [nameof(Command)] = Command,
        [nameof(Layers)] = Layers,
        [nameof(Cpu)] = Cpu,
        [nameof(Globe)] = Globe,
        [nameof(Shield)] = Shield,
        [nameof(Terminal)] = Terminal,
        [nameof(Code)] = Code,
        [nameof(Folder)] = Folder,
        [nameof(FileCode)] = FileCode,
        [nameof(Palette)] = Palette,
        [nameof(Sliders)] = Sliders,
        [nameof(Search)] = Search,
        [nameof(Bell)] = Bell,
        [nameof(Heart)] = Heart,
        [nameof(Star)] = Star,
        [nameof(Bolt)] = Bolt,
        [nameof(Cloud)] = Cloud,
        [nameof(Lock)] = Lock,
        [nameof(Unlock)] = Unlock,
        [nameof(Play)] = Play,
        [nameof(Pause)] = Pause,
        [nameof(Camera)] = Camera,
        [nameof(Compass)] = Compass,
        [nameof(Rocket)] = Rocket,
        [nameof(CheckCircle)] = CheckCircle
    };

    private static readonly string[] OrderedNames =
    {
        nameof(Sparkles), nameof(Command), nameof(Layers), nameof(Cpu), nameof(Globe), nameof(Shield),
        nameof(Terminal), nameof(Code), nameof(Folder), nameof(FileCode), nameof(Palette), nameof(Sliders),
        nameof(Search), nameof(Bell), nameof(Heart), nameof(Star), nameof(Bolt), nameof(Cloud),
        nameof(Lock), nameof(Unlock), nameof(Play), nameof(Pause), nameof(Camera), nameof(Compass),
        nameof(Rocket), nameof(CheckCircle)
    };

    /// <summary>
    /// Case-insensitive read-only dictionary of all built-in 24x24 SVG vector presets.
    /// </summary>
    public static IReadOnlyDictionary<string, string> All => Catalog;

    /// <summary>
    /// Ordered list of all built-in preset names.
    /// </summary>
    public static IReadOnlyList<string> Names => OrderedNames;

    /// <summary>
    /// Looks up a preset SVG path string by name (case-insensitive).
    /// </summary>
    public static bool TryGet(string? name, out string pathData)
    {
        if (!string.IsNullOrWhiteSpace(name) && Catalog.TryGetValue(name!.Trim(), out string? found))
        {
            pathData = found;
            return true;
        }

        pathData = string.Empty;
        return false;
    }

    /// <summary>
    /// Returns the SVG path string for <paramref name="name"/>, or <see langword="null"/> if unknown.
    /// </summary>
    public static string? Get(string? name) =>
        TryGet(name, out string found) ? found : null;
}

/// <summary>
/// Native resolution-independent SVG vector path icon control supporting raw SVG <c>d</c> path data,
/// 26 built-in SF-Symbols-style <see cref="MacSvgPresets"/>, stroke and solid-fill modes,
/// gradient brushes, rotation, aspect-ratio-preserving scaling, and parsed path caching.
/// </summary>
public class MacSvgIcon : MacElement
{
    private string? _pathData;
    private string? _presetName;
    private string? _svgMarkup;
    private MacSvgDocument? _svgDocument;
    private MacSize _viewBoxSize = new(24f, 24f);
    private float _iconSize = 20f;
    private MacImageStretch _stretch = MacImageStretch.Uniform;
    private MacColor? _tintColor;
    private MacColor? _fillColor;
    private MacColor? _strokeColor;
    private float _strokeWidth = 1.75f;
    private bool _useStrokeMode = true;
    private MacBrush? _gradientBrush;
    private float _rotationDegrees;

    // Parsed path & scaled path caches
    private string? _cachedSourcePathData;
    private MacVectorPath _cachedParsedPath = new();
    private MacVectorPath? _cachedScaledPath;
    private MacRect _cachedTargetRect = MacRect.Empty;
    private MacSize _cachedViewBox = MacSize.Zero;
    private MacImageStretch _cachedStretch = MacImageStretch.Uniform;

    public MacSvgIcon()
    {
        IsHitTestVisible = false;
    }

    /// <summary>
    /// Initializes a new <see cref="MacSvgIcon"/> from either a built-in preset name in <see cref="MacSvgPresets"/>
    /// or a raw SVG <c>d</c> path data string.
    /// </summary>
    public MacSvgIcon(string presetOrPath, float iconSize = 20f)
        : this()
    {
        _iconSize = SanitizeIconSize(iconSize);
        if (MacSvgPresets.TryGet(presetOrPath, out _))
            _presetName = presetOrPath;
        else
            _pathData = presetOrPath;
    }

    /// <summary>
    /// Creates a <see cref="MacSvgIcon"/> configured to render a full multi-layer color SVG XML document.
    /// </summary>
    public static MacSvgIcon FromSvgXml(string svgXml, float size = 24f)
    {
        MacSvgDocument doc = MacSvgDocument.Parse(svgXml);
        var icon = new MacSvgIcon
        {
            IconSize = size
        };
        icon._svgMarkup = svgXml;
        icon.SetSvgDocumentCore(doc);
        return icon;
    }

    /// <summary>
    /// Creates a <see cref="MacSvgIcon"/> by loading and parsing a full multi-layer color SVG file from disk.
    /// </summary>
    public static MacSvgIcon FromSvgFile(string path, float size = 24f)
    {
        MacSvgDocument doc = MacSvgDocument.FromFile(path);
        return new MacSvgIcon
        {
            SvgDocument = doc,
            IconSize = size
        };
    }

    /// <summary>
    /// Optional parsed multi-layer color <see cref="MacSvgDocument"/>. When assigned, renders full color
    /// gradients, shapes, and layers instead of the monochrome <see cref="PathData"/>/<see cref="PresetName"/>.
    /// </summary>
    public MacSvgDocument? SvgDocument
    {
        get => _svgDocument;
        set
        {
            if (ReferenceEquals(_svgDocument, value))
                return;
            _svgMarkup = null;
            SetSvgDocumentCore(value);
        }
    }

    /// <summary>
    /// Convenience property accepting raw W3C SVG XML markup. Assigning non-empty markup parses it via
    /// <see cref="MacSvgDocument.Parse"/> and updates <see cref="SvgDocument"/>; assigning
    /// <see langword="null"/>, empty, or whitespace clears <see cref="SvgDocument"/> to <see langword="null"/>.
    /// </summary>
    public string? SvgMarkup
    {
        get => _svgMarkup;
        set
        {
            if (string.Equals(_svgMarkup, value, StringComparison.Ordinal) &&
                (!string.IsNullOrWhiteSpace(value) || _svgDocument == null))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                _svgMarkup = value;
                SetSvgDocumentCore(null);
                return;
            }

            MacSvgDocument parsed = MacSvgDocument.Parse(value!);
            _svgMarkup = value;
            SetSvgDocumentCore(parsed);
        }
    }

    /// <summary>
    /// Raw SVG <c>d</c> path data string. Takes precedence over <see cref="PresetName"/> when non-empty.
    /// </summary>
    public string? PathData
    {
        get => _pathData;
        set
        {
            if (string.Equals(_pathData, value, StringComparison.Ordinal))
                return;
            _pathData = value;
            _cachedScaledPath = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional built-in preset name resolved via <see cref="MacSvgPresets"/> when <see cref="PathData"/> is empty.
    /// </summary>
    public string? PresetName
    {
        get => _presetName;
        set
        {
            if (string.Equals(_presetName, value, StringComparison.Ordinal))
                return;
            _presetName = value;
            _cachedScaledPath = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Source coordinate space dimensions of the SVG path (defaults to 24x24).
    /// </summary>
    public MacSize ViewBoxSize
    {
        get => _viewBoxSize;
        set
        {
            MacSize sanitized = new(Math.Max(0.001f, value.Width), Math.Max(0.001f, value.Height));
            if (_viewBoxSize == sanitized)
                return;
            _viewBoxSize = sanitized;
            _cachedScaledPath = null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Desired icon dimension in DIPs used during layout measurement (defaults to 20).
    /// Set to <c>0</c> to measure using the natural <see cref="SvgDocument"/> viewBox or <see cref="ViewBoxSize"/> dimensions.
    /// </summary>
    public float IconSize
    {
        get => _iconSize;
        set
        {
            float sanitized = SanitizeIconSize(value);
            if (MathHelper.Approximately(_iconSize, sanitized))
                return;
            _iconSize = sanitized;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Controls how the vector icon or <see cref="SvgDocument"/> fills the available bounds
    /// (<see cref="MacImageStretch.Uniform"/>, <see cref="MacImageStretch.Fill"/>,
    /// <see cref="MacImageStretch.None"/>, or <see cref="MacImageStretch.UniformToFill"/>).
    /// Defaults to <see cref="MacImageStretch.Uniform"/>.
    /// </summary>
    public MacImageStretch Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch == value)
                return;
            _stretch = value;
            _cachedScaledPath = null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional tint color override applied as <c>currentColor</c> when rendering <see cref="SvgDocument"/>,
    /// and used as the fallback monochrome icon color when <see cref="FillColor"/> and <see cref="StrokeColor"/> are unset.
    /// </summary>
    public MacColor? TintColor
    {
        get => _tintColor;
        set
        {
            if (_tintColor == value)
                return;
            _tintColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional explicit solid fill color.
    /// </summary>
    public MacColor? FillColor
    {
        get => _fillColor;
        set
        {
            if (_fillColor == value)
                return;
            _fillColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional explicit stroke color.
    /// </summary>
    public MacColor? StrokeColor
    {
        get => _strokeColor;
        set
        {
            if (_strokeColor == value)
                return;
            _strokeColor = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Stroke thickness in DIPs when drawing outlines (defaults to 1.75).
    /// </summary>
    public float StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            float clamped = Math.Max(0f, value);
            if (MathHelper.Approximately(_strokeWidth, clamped))
                return;
            _strokeWidth = clamped;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// When <see langword="true"/> (default), renders crisp SF-Symbols-style strokes using <see cref="StrokeWidth"/>;
    /// when <see langword="false"/>, renders a solid filled silhouette.
    /// </summary>
    public bool UseStrokeMode
    {
        get => _useStrokeMode;
        set
        {
            if (_useStrokeMode == value)
                return;
            _useStrokeMode = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Optional gradient or custom brush used to fill the vector path.
    /// </summary>
    public MacBrush? GradientBrush
    {
        get => _gradientBrush;
        set
        {
            if (Equals(_gradientBrush, value))
                return;
            _gradientBrush = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Clockwise rotation in degrees around the center of the icon bounds.
    /// </summary>
    public float RotationDegrees
    {
        get => _rotationDegrees;
        set
        {
            if (MathHelper.Approximately(_rotationDegrees, value))
                return;
            _rotationDegrees = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Returns the cached parsed <see cref="MacVectorPath"/> in unscaled <see cref="ViewBoxSize"/> coordinates.
    /// </summary>
    public MacVectorPath ParsedPath => EnsureParsedPath();

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Image;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrEmpty(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrEmpty(_presetName))
            return _presetName!;
        return Name ?? string.Empty;
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize sourceBox = ResolveSourceViewBoxSize();
        float vbW = Math.Max(0.001f, sourceBox.Width);
        float vbH = Math.Max(0.001f, sourceBox.Height);

        float w;
        float h;
        if (_iconSize <= 0f)
        {
            w = vbW;
            h = vbH;
        }
        else
        {
            w = _iconSize;
            h = _iconSize;
            if (vbW > vbH)
                h = _iconSize * (vbH / vbW);
            else if (vbH > vbW)
                w = _iconSize * (vbW / vbH);
        }

        return new MacSize(w + Padding.Horizontal, h + Padding.Vertical);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacRect inner = Bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        if (_svgDocument != null)
        {
            RenderSvgDocument(canvas, inner, _svgDocument);
            return;
        }

        MacVectorPath rawPath = EnsureParsedPath();
        if (rawPath.Commands.Count == 0)
            return;

        MacVectorPath scaledPath = GetOrBuildScaledPath(rawPath, inner);
        if (scaledPath.Commands.Count == 0)
            return;

        MacTheme theme = EffectiveTheme;
        ResolveFillAndStroke(theme, out MacBrush? fill, out MacColor? stroke);

        bool hasRotation = Math.Abs(_rotationDegrees) > 0.001f;
        bool needsClip = _stretch == MacImageStretch.UniformToFill ||
            (_stretch == MacImageStretch.None &&
             (_viewBoxSize.Width > inner.Width + 0.001f || _viewBoxSize.Height > inner.Height + 0.001f));

        if (hasRotation || needsClip)
        {
            canvas.Save();
            try
            {
                if (needsClip)
                    canvas.ClipRect(inner);
                if (hasRotation)
                    canvas.Rotate(_rotationDegrees, inner.CenterX, inner.CenterY);
                canvas.DrawPath(scaledPath, fill, stroke, _strokeWidth, roundCap: true);
            }
            finally
            {
                canvas.Restore();
            }
        }
        else
        {
            canvas.DrawPath(scaledPath, fill, stroke, _strokeWidth, roundCap: true);
        }
    }

    private void SetSvgDocumentCore(MacSvgDocument? value)
    {
        if (ReferenceEquals(_svgDocument, value))
            return;

        _svgDocument = value;
        if (value != null && !value.ViewBox.IsEmpty)
            _viewBoxSize = value.ViewBox.Size;
        _cachedScaledPath = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private static float SanitizeIconSize(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) || value <= 0f ? 0f : value;

    private MacSize ResolveSourceViewBoxSize()
    {
        if (_svgDocument != null)
        {
            if (!_svgDocument.ViewBox.IsEmpty)
                return _svgDocument.ViewBox.Size;
            if (_svgDocument.Width > 0f && _svgDocument.Height > 0f)
                return new MacSize(_svgDocument.Width, _svgDocument.Height);
        }

        return _viewBoxSize;
    }

    private void RenderSvgDocument(IMacCanvas canvas, MacRect inner, MacSvgDocument doc)
    {
        MacColor currentColor = _tintColor ?? _fillColor ?? _strokeColor ?? EffectiveTheme.LabelColor;
        MacSize sourceBox = ResolveSourceViewBoxSize();
        float vbW = Math.Max(0.001f, sourceBox.Width);
        float vbH = Math.Max(0.001f, sourceBox.Height);

        bool hasRotation = Math.Abs(_rotationDegrees) > 0.001f;

        if (_stretch == MacImageStretch.Fill)
        {
            float sx = inner.Width / vbW;
            float sy = inner.Height / vbH;
            bool nonUniform = !MathHelper.Approximately(sx, sy);

            if (hasRotation || nonUniform)
            {
                canvas.Save();
                try
                {
                    if (hasRotation)
                        canvas.Rotate(_rotationDegrees, inner.CenterX, inner.CenterY);

                    if (nonUniform)
                    {
                        canvas.Translate(inner.X, inner.Y);
                        canvas.Scale(sx, sy);
                        doc.Render(canvas, new MacRect(0f, 0f, vbW, vbH), EffectiveOpacity, currentColor);
                    }
                    else
                    {
                        doc.Render(canvas, inner, EffectiveOpacity, currentColor);
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                doc.Render(canvas, inner, EffectiveOpacity, currentColor);
            }

            return;
        }

        MacRect destRect = ComputeSvgRenderRect(inner, vbW, vbH, _stretch);
        bool needsClip = _stretch == MacImageStretch.UniformToFill ||
            (_stretch == MacImageStretch.None && (vbW > inner.Width + 0.001f || vbH > inner.Height + 0.001f));

        if (hasRotation || needsClip)
        {
            canvas.Save();
            try
            {
                if (needsClip)
                    canvas.ClipRect(inner);
                if (hasRotation)
                    canvas.Rotate(_rotationDegrees, inner.CenterX, inner.CenterY);
                doc.Render(canvas, destRect, EffectiveOpacity, currentColor);
            }
            finally
            {
                canvas.Restore();
            }
        }
        else
        {
            doc.Render(canvas, destRect, EffectiveOpacity, currentColor);
        }
    }

    private static MacRect ComputeSvgRenderRect(MacRect bounds, float contentWidth, float contentHeight, MacImageStretch stretch)
    {
        float srcW = Math.Max(0.001f, contentWidth);
        float srcH = Math.Max(0.001f, contentHeight);

        switch (stretch)
        {
            case MacImageStretch.None:
                return new MacRect(
                    bounds.X + (bounds.Width - srcW) * 0.5f,
                    bounds.Y + (bounds.Height - srcH) * 0.5f,
                    srcW,
                    srcH);

            case MacImageStretch.Fill:
                return bounds;

            case MacImageStretch.UniformToFill:
            {
                float fillScale = Math.Max(bounds.Width / srcW, bounds.Height / srcH);
                float drawW = srcW * fillScale;
                float drawH = srcH * fillScale;
                return new MacRect(
                    bounds.X + (bounds.Width - drawW) * 0.5f,
                    bounds.Y + (bounds.Height - drawH) * 0.5f,
                    drawW,
                    drawH);
            }

            case MacImageStretch.Uniform:
            default:
            {
                float scale = Math.Min(bounds.Width / srcW, bounds.Height / srcH);
                float drawW = srcW * scale;
                float drawH = srcH * scale;
                return new MacRect(
                    bounds.X + (bounds.Width - drawW) * 0.5f,
                    bounds.Y + (bounds.Height - drawH) * 0.5f,
                    drawW,
                    drawH);
            }
        }
    }

    private string? ResolveEffectivePathData()
    {
        if (!string.IsNullOrWhiteSpace(_pathData))
            return _pathData;

        return MacSvgPresets.Get(_presetName);
    }

    private MacVectorPath EnsureParsedPath()
    {
        string? effective = ResolveEffectivePathData();
        if (string.Equals(_cachedSourcePathData, effective, StringComparison.Ordinal))
            return _cachedParsedPath;

        _cachedSourcePathData = effective;
        _cachedParsedPath = MacSvgPathParser.Parse(effective);
        _cachedScaledPath = null;
        return _cachedParsedPath;
    }

    private MacVectorPath GetOrBuildScaledPath(MacVectorPath rawPath, MacRect targetRect)
    {
        if (_cachedScaledPath != null &&
            _cachedTargetRect == targetRect &&
            _cachedViewBox == _viewBoxSize &&
            _cachedStretch == _stretch)
        {
            return _cachedScaledPath;
        }

        float vbW = Math.Max(0.001f, _viewBoxSize.Width);
        float vbH = Math.Max(0.001f, _viewBoxSize.Height);
        MacRect renderRect = ComputeSvgRenderRect(targetRect, vbW, vbH, _stretch);
        float scaleX = renderRect.Width / vbW;
        float scaleY = renderRect.Height / vbH;
        float ox = renderRect.X;
        float oy = renderRect.Y;

        var transformed = new MacVectorPath
        {
            FillRule = rawPath.FillRule
        };
        IReadOnlyList<MacPathCommand> commands = rawPath.Commands;
        for (int i = 0; i < commands.Count; i++)
        {
            MacPathCommand cmd = commands[i];
            switch (cmd.Verb)
            {
                case MacPathVerb.MoveTo:
                    transformed.MoveTo(ox + cmd.X1 * scaleX, oy + cmd.Y1 * scaleY);
                    break;

                case MacPathVerb.LineTo:
                    transformed.LineTo(ox + cmd.X1 * scaleX, oy + cmd.Y1 * scaleY);
                    break;

                case MacPathVerb.QuadTo:
                    transformed.QuadTo(
                        ox + cmd.X1 * scaleX, oy + cmd.Y1 * scaleY,
                        ox + cmd.X2 * scaleX, oy + cmd.Y2 * scaleY);
                    break;

                case MacPathVerb.CubicTo:
                    transformed.CubicTo(
                        ox + cmd.X1 * scaleX, oy + cmd.Y1 * scaleY,
                        ox + cmd.X2 * scaleX, oy + cmd.Y2 * scaleY,
                        ox + cmd.X3 * scaleX, oy + cmd.Y3 * scaleY);
                    break;

                case MacPathVerb.Close:
                    transformed.Close();
                    break;
            }
        }

        _cachedScaledPath = transformed;
        _cachedTargetRect = targetRect;
        _cachedViewBox = _viewBoxSize;
        _cachedStretch = _stretch;
        return transformed;
    }

    private void ResolveFillAndStroke(MacTheme theme, out MacBrush? fill, out MacColor? stroke)
    {
        if (_gradientBrush != null)
        {
            fill = ApplyBrushOpacity(_gradientBrush);
            stroke = _strokeColor.HasValue ? ApplyElementOpacity(_strokeColor.Value) : (MacColor?)null;
            return;
        }

        bool hasExplicitColor = _fillColor.HasValue || _strokeColor.HasValue;
        if (!hasExplicitColor)
        {
            MacColor defaultColor = ApplyElementOpacity(_tintColor ?? theme.LabelColor);
            if (_useStrokeMode)
            {
                fill = null;
                stroke = defaultColor;
            }
            else
            {
                fill = new MacSolidBrush(defaultColor);
                stroke = null;
            }
            return;
        }

        if (_useStrokeMode)
        {
            fill = _fillColor.HasValue ? new MacSolidBrush(ApplyElementOpacity(_fillColor.Value)) : null;
            stroke = _strokeColor.HasValue ? ApplyElementOpacity(_strokeColor.Value) : (MacColor?)null;
        }
        else
        {
            MacColor resolvedFill = _fillColor ?? _strokeColor!.Value;
            fill = new MacSolidBrush(ApplyElementOpacity(resolvedFill));
            stroke = _fillColor.HasValue && _strokeColor.HasValue
                ? ApplyElementOpacity(_strokeColor.Value)
                : (MacColor?)null;
        }
    }

    private MacBrush ApplyBrushOpacity(MacBrush brush)
    {
        if (EffectiveOpacity >= 0.999f)
            return brush;

        if (brush is MacSolidBrush solid)
            return new MacSolidBrush(ApplyElementOpacity(solid.Color));

        if (brush is MacLinearGradientBrush gradient)
        {
            var stops = new MacGradientStop[gradient.Stops.Count];
            for (int i = 0; i < gradient.Stops.Count; i++)
            {
                MacGradientStop s = gradient.Stops[i];
                stops[i] = new MacGradientStop(s.Offset, ApplyElementOpacity(s.Color));
            }
            return new MacLinearGradientBrush(gradient.StartPoint, gradient.EndPoint, stops);
        }

        return brush;
    }
}
