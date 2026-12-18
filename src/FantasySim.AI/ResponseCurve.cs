using System;

namespace FantasySim.AI
{
    public enum CurveType { Linear, Quadratic, Logistic, Logit, Step }

    /// <summary>
    /// Maps a normalised input (0..1) to a utility (0..1). Classic shapes from utility AI literature:
    /// y = slope * (x - xShift)^exponent + yShift for polynomial curves, plus logistic and step.
    /// </summary>
    public readonly struct ResponseCurve
    {
        public readonly CurveType Type;
        public readonly float Slope;
        public readonly float Exponent;
        public readonly float XShift;
        public readonly float YShift;

        public ResponseCurve(CurveType type, float slope = 1f, float exponent = 1f, float xShift = 0f, float yShift = 0f)
        {
            Type = type; Slope = slope; Exponent = exponent; XShift = xShift; YShift = yShift;
        }

        public static ResponseCurve Linear => new ResponseCurve(CurveType.Linear);
        public static ResponseCurve InverseLinear => new ResponseCurve(CurveType.Linear, -1f, 1f, 0f, 1f);
        public static ResponseCurve Quadratic => new ResponseCurve(CurveType.Quadratic, 1f, 2f);
        public static ResponseCurve InverseQuadratic => new ResponseCurve(CurveType.Quadratic, -1f, 2f, 0f, 1f);
        /// <summary>Soft switch around x = 0.5.</summary>
        public static ResponseCurve Sigmoid => new ResponseCurve(CurveType.Logistic, 10f, 1f, 0.5f);
        public static ResponseCurve Threshold(float at) => new ResponseCurve(CurveType.Step, 1f, 1f, at);
        public static ResponseCurve Constant(float value) => new ResponseCurve(CurveType.Linear, 0f, 1f, 0f, value);

        public float Evaluate(float x)
        {
            x = Clamp01(x);
            float y;
            switch (Type)
            {
                case CurveType.Linear:
                    y = Slope * (x - XShift) + YShift;
                    break;
                case CurveType.Quadratic:
                    y = Slope * MathF.Pow(MathF.Abs(x - XShift), Exponent) + YShift;
                    break;
                case CurveType.Logistic:
                    y = 1f / (1f + MathF.Exp(-Slope * (x - XShift))) + YShift;
                    break;
                case CurveType.Logit:
                    float p = Clamp(x - XShift, 0.001f, 0.999f);
                    y = (MathF.Log(p / (1f - p)) / Slope + 1f) * 0.5f + YShift;
                    break;
                case CurveType.Step:
                    y = x >= XShift ? Slope + YShift : YShift;
                    break;
                default:
                    y = x;
                    break;
            }
            return Clamp01(y);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
    }
}
