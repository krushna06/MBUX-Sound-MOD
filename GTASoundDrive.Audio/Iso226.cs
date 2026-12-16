using System;

namespace GTASoundDrive.Audio
{ 
    public static class Iso226
    {
        private struct Contour
        {
            public readonly double F;
            public readonly double Af;
            public readonly double Lu;
            public readonly double Tf;

            public Contour(double f, double af, double lu, double tf)
            {
                F = f; Af = af; Lu = lu; Tf = tf;
            }
        }

        private static readonly Contour[] Table =
        {
            new Contour(20,    0.532, -31.6, 78.5),
            new Contour(25,    0.506, -27.2, 68.7),
            new Contour(31.5,  0.480, -23.0, 59.5),
            new Contour(40,    0.455, -19.1, 51.1),
            new Contour(50,    0.432, -15.9, 44.0),
            new Contour(63,    0.409, -13.0, 37.5),
            new Contour(80,    0.387, -10.3, 31.5),
            new Contour(100,   0.367,  -8.1, 26.5),
            new Contour(125,   0.349,  -6.2, 22.1),
            new Contour(160,   0.330,  -4.5, 17.9),
            new Contour(200,   0.315,  -3.1, 14.4),
            new Contour(250,   0.301,  -2.0, 11.4),
            new Contour(315,   0.288,  -1.1,  8.6),
            new Contour(400,   0.276,  -0.4,  6.2),
            new Contour(500,   0.267,   0.0,  4.4),
            new Contour(630,   0.259,   0.3,  3.0),
            new Contour(800,   0.253,   0.5,  2.2),
            new Contour(1000,  0.250,   0.0,  2.4),
            new Contour(1250,  0.246,  -2.7,  3.5),
            new Contour(1600,  0.244,  -4.1,  1.7),
            new Contour(2000,  0.243,  -1.0, -1.3),
            new Contour(2500,  0.243,   1.7, -4.2),
            new Contour(3150,  0.243,   2.5, -6.0),
            new Contour(4000,  0.242,   1.2, -5.4),
            new Contour(5000,  0.242,  -2.1, -1.5),
            new Contour(6300,  0.245,  -7.1,  6.0),
            new Contour(8000,  0.254, -11.2, 12.6),
            new Contour(10000, 0.271, -10.7, 13.9),
            new Contour(12500, 0.301,  -3.1, 12.3),
        };

        private const double ReferencePhon = 85.0;

                                                                                 
        public static double Spl(double phon, double freq)
        {
            Contour t = Interpolate(freq);
            double inner = 4.47e-3 * (Math.Pow(10.0, 0.025 * phon) - 1.15)
                         + Math.Pow(0.4 * Math.Pow(10.0, (t.Tf + t.Lu) / 10.0 - 9.0), t.Af);
            if (inner <= 0) return 0;
            return 10.0 / t.Af * Math.Log10(inner) - t.Lu + 94.0;
        }

                     
                                                                                   
                                                                                     
                                   
                      
        public static double CompensationDb(double listeningPhon, double freq)
        {
            double atFreq = Spl(listeningPhon, freq) - Spl(ReferencePhon, freq);
            double at1k = Spl(listeningPhon, 1000) - Spl(ReferencePhon, 1000);
            return Clamp(atFreq - at1k, -8.0, 14.0);
        }

        public static void GetLowMidHigh(double listeningPhon, out double low, out double mid, out double high)
        {
            low = CompensationDb(listeningPhon, 100);
            mid = CompensationDb(listeningPhon, 1200);
            high = CompensationDb(listeningPhon, 8000);
        }

        private static Contour Interpolate(double freq)
        {
            if (freq <= Table[0].F) return Table[0];
            if (freq >= Table[Table.Length - 1].F) return Table[Table.Length - 1];

            double lf = Math.Log(freq);
            for (int i = 0; i < Table.Length - 1; i++)
            {
                if (freq <= Table[i + 1].F)
                {
                    double a = Math.Log(Table[i].F);
                    double b = Math.Log(Table[i + 1].F);
                    double u = (lf - a) / (b - a);
                    if (u < 0) u = 0;
                    if (u > 1) u = 1;
                    return new Contour(
                        freq,
                        Lerp(Table[i].Af, Table[i + 1].Af, u),
                        Lerp(Table[i].Lu, Table[i + 1].Lu, u),
                        Lerp(Table[i].Tf, Table[i + 1].Tf, u));
                }
            }
            return Table[Table.Length - 1];
        }

        private static double Lerp(double a, double b, double u) { return a + (b - a) * u; }
        private static double Clamp(double x, double a, double b) { return x < a ? a : (x > b ? b : x); }
    }
}
