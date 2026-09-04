using System;
using System.IO;
using System.Xml.Serialization;

namespace PrivacyAperture
{
    [Serializable]
    public sealed class AppSettings
    {
        public int ClearRadius = 180;
        public int BlurStrength = 1;
        public int DimPercent = 0;
        public int IdleSeconds = 60;
        public bool AutoFullShield = true;
        public bool StartProtected = true;
        public bool HasSeenStartupGuide = false;

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PrivacyAperture",
                    "settings.xml");
            }
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                ClearRadius = ClearRadius,
                BlurStrength = BlurStrength,
                DimPercent = DimPercent,
                IdleSeconds = IdleSeconds,
                AutoFullShield = AutoFullShield,
                StartProtected = StartProtected,
                HasSeenStartupGuide = HasSeenStartupGuide
            };
        }

        public void Normalize()
        {
            ClearRadius = Clamp(ClearRadius, 70, 520);
            BlurStrength = Clamp(BlurStrength, 0, 30);
            DimPercent = Clamp(DimPercent, 0, 70);
            IdleSeconds = Clamp(IdleSeconds, 30, 1800);
            IdleSeconds = ((IdleSeconds + 15) / 30) * 30;
        }

        public static AppSettings Load()
        {
            return LoadFrom(DefaultPath);
        }

        public static AppSettings LoadFrom(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return new AppSettings();
                }

                XmlSerializer serializer = new XmlSerializer(typeof(AppSettings));
                using (FileStream stream = File.OpenRead(path))
                {
                    AppSettings result = serializer.Deserialize(stream) as AppSettings;
                    if (result == null)
                    {
                        result = new AppSettings();
                    }
                    result.Normalize();
                    return result;
                }
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void Save()
        {
            SaveTo(DefaultPath);
        }

        public void SaveTo(string path)
        {
            Normalize();
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temporaryPath = path + ".tmp";
            XmlSerializer serializer = new XmlSerializer(typeof(AppSettings));
            using (FileStream stream = File.Create(temporaryPath))
            {
                serializer.Serialize(stream, this);
            }

            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }
}
