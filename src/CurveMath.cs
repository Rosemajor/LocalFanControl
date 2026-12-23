using System;
using System.Collections.Generic;
using System.Globalization;

namespace LocalFanControl
{
    public sealed class CurvePoint
    {
        public double Temperature { get; set; }
        public double Duty { get; set; }

        public CurvePoint(double temperature, double duty)
        {
            Temperature = temperature;
            Duty = duty;
        }
    }

    public static class CurveMath
    {
        public static List<CurvePoint> Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("温度曲线不能为空。");

            var points = new List<CurvePoint>();
            string[] tokens = text.Split(new[] { ' ', '\t', '\r', '\n', ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                string[] pair = token.Split(':');
                if (pair.Length != 2)
                    throw new ArgumentException("曲线格式应为“温度:占空比”，例如 30:30 45:40。");
                double temperature;
                double duty;
                if (!double.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out temperature) ||
                    !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out duty))
                    throw new ArgumentException("曲线包含无法识别的数字。");
                if (double.IsNaN(temperature) || double.IsInfinity(temperature) || temperature < -20 || temperature > 120)
                    throw new ArgumentException("温度必须在 -20 到 120°C 之间。");
                if (double.IsNaN(duty) || double.IsInfinity(duty) || duty < 0 || duty > 100)
                    throw new ArgumentException("占空比必须在 0 到 100% 之间。");
                if (points.Count > 0 && temperature <= points[points.Count - 1].Temperature)
                    throw new ArgumentException("曲线温度必须严格递增。");
                points.Add(new CurvePoint(temperature, duty));
            }
            if (points.Count < 2)
                throw new ArgumentException("曲线至少需要两个节点。");
            return points;
        }

        public static string Format(IEnumerable<CurvePoint> points)
        {
            var parts = new List<string>();
            foreach (CurvePoint point in points)
                parts.Add(point.Temperature.ToString("0.##", CultureInfo.InvariantCulture) + ":" + point.Duty.ToString("0.##", CultureInfo.InvariantCulture));
            return string.Join(" ", parts);
        }

        public static double DutyForTemperature(IList<CurvePoint> points, double temperature)
        {
            if (points == null || points.Count == 0)
                throw new ArgumentException("温度曲线不能为空。");
            if (temperature <= points[0].Temperature)
                return ClampDuty(points[0].Duty);
            if (temperature >= points[points.Count - 1].Temperature)
                return ClampDuty(points[points.Count - 1].Duty);

            for (int i = 1; i < points.Count; i++)
            {
                CurvePoint right = points[i];
                if (temperature <= right.Temperature)
                {
                    CurvePoint left = points[i - 1];
                    double span = right.Temperature - left.Temperature;
                    if (span <= 0)
                        return ClampDuty(right.Duty);
                    double ratio = (temperature - left.Temperature) / span;
                    return ClampDuty(left.Duty + (right.Duty - left.Duty) * ratio);
                }
            }
            return ClampDuty(points[points.Count - 1].Duty);
        }

        public static bool ShouldApplyDuty(double target, double lastDuty, double temperature, double? lastDecisionTemperature, double hysteresis)
        {
            if (lastDuty < 0)
                return true;
            if (target > lastDuty + 0.4)
                return true;
            return lastDecisionTemperature.HasValue &&
                   temperature <= lastDecisionTemperature.Value - hysteresis &&
                   target < lastDuty - 0.4;
        }

        private static double ClampDuty(double duty)
        {
            if (double.IsNaN(duty))
                return 0;
            if (duty < 0)
                return 0;
            if (duty > 100)
                return 100;
            return duty;
        }
    }
}
