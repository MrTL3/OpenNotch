// SPDX-License-Identifier: MPL-2.0
using OpenNotch.Core;

namespace OpenNotch.Productivity;

/// <summary>
/// 100% offline astronomical solar prayer times calculator using Muslim World League (MWL)
/// standard angles (Fajr 18°, Isha 17°), Shafi'i Asr shadow factor (1), and -0.833° horizon refraction.
/// </summary>
public sealed class PrayerTimesService : IPrayerTimesService
{
    private const double FajrDepressionDegrees = 18.0;
    private const double IshaDepressionDegrees = 17.0;
    private const double SunriseHorizonDegrees = 0.833;
    private const double ShafiAsrShadowFactor = 1.0;

    public PrayerTimesSnapshot CalculateForDate(DateOnly date, double latitude, double longitude, TimeSpan utcOffset)
    {
        var clampedLat = Math.Clamp(latitude, -66.0, 66.0);
        var clampedLon = Math.Clamp(longitude, -180.0, 180.0);
        var offsetHours = utcOffset.TotalHours;

        var times = ComputeDayTimes(date, clampedLat, clampedLon, offsetHours);

        var nowLocal = DateTimeOffset.UtcNow.ToOffset(utcOffset);
        var todayLocal = DateOnly.FromDateTime(nowLocal.DateTime);
        var nowTime = TimeOnly.FromDateTime(nowLocal.DateTime);

        (string Name, TimeOnly Time)[] schedule =
        [
            ("Fajr", times.Fajr),
            ("Sunrise", times.Sunrise),
            ("Dhuhr", times.Dhuhr),
            ("Asr", times.Asr),
            ("Maghrib", times.Maghrib),
            ("Isha", times.Isha)
        ];

        string nextName;
        TimeSpan timeUntilNext;

        if (date == todayLocal)
        {
            var upcoming = schedule.FirstOrDefault(p => p.Time > nowTime);
            if (!string.IsNullOrEmpty(upcoming.Name))
            {
                nextName = upcoming.Name;
                timeUntilNext = upcoming.Time.ToTimeSpan() - nowTime.ToTimeSpan();
            }
            else
            {
                var tomorrow = ComputeDayTimes(date.AddDays(1), clampedLat, clampedLon, offsetHours);
                nextName = "Fajr";
                timeUntilNext = (TimeSpan.FromHours(24) - nowTime.ToTimeSpan()) + tomorrow.Fajr.ToTimeSpan();
            }
        }
        else
        {
            nextName = "Fajr";
            var targetDateTime = new DateTimeOffset(date.ToDateTime(times.Fajr), utcOffset);
            var diff = targetDateTime - nowLocal;
            timeUntilNext = diff > TimeSpan.Zero ? diff : TimeSpan.Zero;
        }

        return new PrayerTimesSnapshot(
            Date: date,
            Fajr: times.Fajr,
            Sunrise: times.Sunrise,
            Dhuhr: times.Dhuhr,
            Asr: times.Asr,
            Maghrib: times.Maghrib,
            Isha: times.Isha,
            NextPrayerName: nextName,
            TimeUntilNext: timeUntilNext);
    }

    private static DayPrayerTimes ComputeDayTimes(DateOnly date, double lat, double lon, double offsetHours)
    {
        var jDate = JulianDate(date.Year, date.Month, date.Day) - lon / (15.0 * 24.0);

        // Initial approximate day fractions
        var fajr = 5.0 / 24.0;
        var sunrise = 6.0 / 24.0;
        var dhuhr = 12.0 / 24.0;
        var asr = 13.0 / 24.0;
        var maghrib = 18.0 / 24.0;
        var isha = 18.0 / 24.0;

        // Two refinement iterations give sub-minute astronomical accuracy
        for (var i = 0; i < 2; i++)
        {
            fajr = ComputeAngleTime(jDate + fajr, FajrDepressionDegrees, lat, isCounterClockwise: true);
            sunrise = ComputeAngleTime(jDate + sunrise, SunriseHorizonDegrees, lat, isCounterClockwise: true);
            dhuhr = ComputeMidDay(jDate + dhuhr);
            asr = ComputeAsrTime(jDate + asr, ShafiAsrShadowFactor, lat);
            maghrib = ComputeAngleTime(jDate + maghrib, SunriseHorizonDegrees, lat, isCounterClockwise: false);
            isha = ComputeAngleTime(jDate + isha, IshaDepressionDegrees, lat, isCounterClockwise: false);

            // Convert hours back to day fractions for next iteration
            fajr /= 24.0;
            sunrise /= 24.0;
            dhuhr /= 24.0;
            asr /= 24.0;
            maghrib /= 24.0;
            isha /= 24.0;
        }

        // Convert solar hours to local civil clock hours
        var shift = offsetHours - lon / 15.0;
        return new DayPrayerTimes(
            Fajr: HoursToTimeOnly(fajr * 24.0 + shift),
            Sunrise: HoursToTimeOnly(sunrise * 24.0 + shift),
            Dhuhr: HoursToTimeOnly(dhuhr * 24.0 + shift),
            Asr: HoursToTimeOnly(asr * 24.0 + shift),
            Maghrib: HoursToTimeOnly(maghrib * 24.0 + shift),
            Isha: HoursToTimeOnly(isha * 24.0 + shift));
    }

    private static double ComputeMidDay(double jd)
    {
        var (_, eqT) = SunPosition(jd);
        return FixHour(12.0 - eqT);
    }

    private static double ComputeAngleTime(double jd, double depressionAngleDegrees, double lat, bool isCounterClockwise)
    {
        var (decl, eqT) = SunPosition(jd);
        var noon = FixHour(12.0 - eqT);
        var hourAngle = ComputeSunHourAngle(-depressionAngleDegrees, lat, decl);
        return noon + (isCounterClockwise ? -hourAngle : hourAngle);
    }

    private static double ComputeAsrTime(double jd, double shadowFactor, double lat)
    {
        var (decl, eqT) = SunPosition(jd);
        var noon = FixHour(12.0 - eqT);
        var altitudeDegrees = AcotD(shadowFactor + TanD(Math.Abs(lat - decl)));
        var hourAngle = ComputeSunHourAngle(altitudeDegrees, lat, decl);
        return noon + hourAngle;
    }

    private static double ComputeSunHourAngle(double altitudeDegrees, double lat, double decl)
    {
        var numerator = SinD(altitudeDegrees) - SinD(lat) * SinD(decl);
        var denominator = CosD(lat) * CosD(decl);
        if (Math.Abs(denominator) < 1e-12)
        {
            return 0.0;
        }

        var cosH = Math.Clamp(numerator / denominator, -1.0, 1.0);
        return AcosD(cosH) / 15.0;
    }

    /// <summary>
    /// Computes solar declination (degrees) and equation of time (hours) for the given Julian date.
    /// </summary>
    private static (double DeclinationDegrees, double EquationOfTimeHours) SunPosition(double jd)
    {
        var d = jd - 2451545.0;
        var g = FixAngle(357.529 + 0.98560028 * d);
        var q = FixAngle(280.459 + 0.98564736 * d);
        var l = FixAngle(q + 1.915 * SinD(g) + 0.020 * SinD(2.0 * g));
        var e = 23.439 - 0.00000036 * d;

        var ra = Atan2D(CosD(e) * SinD(l), CosD(l)) / 15.0;
        var decl = AsinD(SinD(e) * SinD(l));
        var eqT = q / 15.0 - FixHour(ra);

        // Normalize EqT to [-12, +12] hours across midnight wrap
        if (eqT > 12.0)
        {
            eqT -= 24.0;
        }
        else if (eqT < -12.0)
        {
            eqT += 24.0;
        }

        return (decl, eqT);
    }

    private static double JulianDate(int year, int month, int day)
    {
        if (month <= 2)
        {
            year -= 1;
            month += 12;
        }

        var a = Math.Floor(year / 100.0);
        var b = 2.0 - a + Math.Floor(a / 4.0);
        return Math.Floor(365.25 * (year + 4716)) + Math.Floor(30.6001 * (month + 1)) + day + b - 1524.5;
    }

    private static TimeOnly HoursToTimeOnly(double hours)
    {
        var normalized = FixHour(hours);
        var totalMinutes = (int)Math.Round(normalized * 60.0, MidpointRounding.AwayFromZero) % (24 * 60);
        if (totalMinutes < 0)
        {
            totalMinutes += 24 * 60;
        }

        return new TimeOnly(totalMinutes / 60, totalMinutes % 60);
    }

    private static double FixAngle(double angle)
    {
        var res = angle % 360.0;
        return res < 0 ? res + 360.0 : res;
    }

    private static double FixHour(double hour)
    {
        var res = hour % 24.0;
        return res < 0 ? res + 24.0 : res;
    }

    private static double SinD(double deg) => Math.Sin(deg * Math.PI / 180.0);
    private static double CosD(double deg) => Math.Cos(deg * Math.PI / 180.0);
    private static double TanD(double deg) => Math.Tan(deg * Math.PI / 180.0);
    private static double AsinD(double x) => Math.Asin(Math.Clamp(x, -1.0, 1.0)) * 180.0 / Math.PI;
    private static double AcosD(double x) => Math.Acos(Math.Clamp(x, -1.0, 1.0)) * 180.0 / Math.PI;
    private static double Atan2D(double y, double x) => Math.Atan2(y, x) * 180.0 / Math.PI;
    private static double AcotD(double x) => Math.Atan(1.0 / x) * 180.0 / Math.PI;

    private readonly record struct DayPrayerTimes(
        TimeOnly Fajr,
        TimeOnly Sunrise,
        TimeOnly Dhuhr,
        TimeOnly Asr,
        TimeOnly Maghrib,
        TimeOnly Isha);
}
