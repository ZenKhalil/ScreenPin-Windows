using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace ScreenPin
{
    public sealed class CapturePreset
    {
        public string Name { get; set; }
        public Rectangle Bounds { get; set; }
    }

    public sealed class AppSettings
    {
        private const int MaxSettingsBytes = 4 * 1024 * 1024;
        private readonly string settingsPath;
        private byte[] savedContents;

        public List<CapturePreset> Presets { get; private set; }
        public string SelectedName { get; set; }
        public string OutputFolder { get; set; }

        private AppSettings(string path)
        {
            settingsPath = Path.GetFullPath(path);
            Presets = new List<CapturePreset>();
            SelectedName = "";
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolderOption.DoNotVerify);
            if (String.IsNullOrEmpty(pictures))
                pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            OutputFolder = Path.Combine(pictures, "ScreenPin");
        }

        public static AppSettings Load()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            return LoadFrom(Path.Combine(local, "ScreenPin", "settings.xml"));
        }

        internal static AppSettings LoadFrom(string path)
        {
            AppSettings settings = new AppSettings(path);
            try
            {
                settings.savedContents = ReadContents(settings.settingsPath);
                if (settings.savedContents != null)
                    settings.Parse(settings.savedContents);
            }
            catch (Exception error)
            {
                if (!(error is XmlException || error is InvalidDataException))
                    throw;
                throw new InvalidDataException("The saved presets could not be opened. " +
                    "Your file is still at " + settings.settingsPath +
                    ". To start fresh, rename it and reopen ScreenPin.\n\n" + error.Message, error);
            }
            return settings;
        }

        private static byte[] ReadContents(string path)
        {
            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read | FileShare.Delete))
                {
                    if (file.Length > MaxSettingsBytes)
                        throw new InvalidDataException("The preset file is too large.");
                    using (BinaryReader reader = new BinaryReader(file))
                        return reader.ReadBytes((int)file.Length);
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static int ReadNumber(XmlElement element, string key)
        {
            int value;
            if (!Int32.TryParse(element.GetAttribute(key), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException("A saved region has an invalid " + key + ".");
            return value;
        }

        private void Parse(byte[] bytes)
        {
            XmlDocument doc = new XmlDocument();
            doc.XmlResolver = null;
            XmlReaderSettings options = new XmlReaderSettings();
            options.DtdProcessing = DtdProcessing.Prohibit;
            options.XmlResolver = null;
            using (MemoryStream data = new MemoryStream(bytes))
            using (XmlReader reader = XmlReader.Create(data, options))
                doc.Load(reader);
            XmlElement root = doc.DocumentElement;
            if (root == null || root.Name != "screenPin" || root.GetAttribute("version") != "1")
                throw new InvalidDataException("Unrecognized preset file format.");

            OutputFolder = root.GetAttribute("outputFolder");
            SelectedName = root.GetAttribute("selected");
            foreach (XmlNode child in root.ChildNodes)
            {
                if (child.NodeType == XmlNodeType.Comment) continue;
                XmlElement item = child as XmlElement;
                if (item == null || item.Name != "preset")
                    throw new InvalidDataException("Unrecognized entry in the preset list.");
                Presets.Add(new CapturePreset {
                    Name = item.GetAttribute("name"),
                    Bounds = new Rectangle(ReadNumber(item, "x"), ReadNumber(item, "y"),
                        ReadNumber(item, "width"), ReadNumber(item, "height"))
                });
            }
            Validate();
        }

        private void Validate()
        {
            if (String.IsNullOrWhiteSpace(OutputFolder) || OutputFolder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new InvalidDataException("Choose a valid screenshot folder.");
            string root = Path.GetPathRoot(OutputFolder);
            if (String.IsNullOrEmpty(root) || root.Length < 2 || root.EndsWith(":", StringComparison.Ordinal))
                throw new InvalidDataException("Choose a screenshot folder with a full path.");

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CapturePreset preset in Presets)
            {
                if (preset == null || String.IsNullOrWhiteSpace(preset.Name) || !names.Add(preset.Name))
                    throw new InvalidDataException("Give each region its own name.");
                Rectangle r = preset.Bounds;
                if (r.Width < 1 || r.Height < 1 || (long)r.X + r.Width > Int32.MaxValue ||
                    (long)r.Y + r.Height > Int32.MaxValue)
                    throw new InvalidDataException("The region size or position is invalid.");
            }
            if (!String.IsNullOrEmpty(SelectedName) && !names.Contains(SelectedName))
                throw new InvalidDataException("The selected region is missing from the preset list.");
        }

        private byte[] Serialize()
        {
            Validate();
            using (MemoryStream buffer = new MemoryStream())
            {
                using (XmlWriter writer = XmlWriter.Create(buffer, new XmlWriterSettings { Indent = true }))
                {
                    writer.WriteStartElement("screenPin");
                    writer.WriteAttributeString("version", "1");
                    writer.WriteAttributeString("outputFolder", OutputFolder);
                    writer.WriteAttributeString("selected", SelectedName ?? "");
                    foreach (CapturePreset preset in Presets)
                    {
                        writer.WriteStartElement("preset");
                        writer.WriteAttributeString("name", preset.Name);
                        writer.WriteAttributeString("x", XmlConvert.ToString(preset.Bounds.X));
                        writer.WriteAttributeString("y", XmlConvert.ToString(preset.Bounds.Y));
                        writer.WriteAttributeString("width", XmlConvert.ToString(preset.Bounds.Width));
                        writer.WriteAttributeString("height", XmlConvert.ToString(preset.Bounds.Height));
                        writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                }
                if (buffer.Length > MaxSettingsBytes)
                    throw new InvalidDataException("The preset list is too large to save.");
                return buffer.ToArray();
            }
        }

        public void Save()
        {
            byte[] next = Serialize();
            string directory = Path.GetDirectoryName(settingsPath);
            Directory.CreateDirectory(directory);
            using (FileStream saveLock = new FileStream(settingsPath + ".lock", FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose))
            {
                byte[] current = ReadContents(settingsPath);
                if (current == null ? savedContents != null : savedContents == null || !current.SequenceEqual(savedContents))
                    throw new IOException("Your presets changed in another window. Reopen ScreenPin to load them.");

                string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (FileStream file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(next, 0, next.Length);
                        file.Flush(true);
                    }
                    if (current == null) File.Move(temp, settingsPath);
                    else File.Replace(temp, settingsPath, null);
                    savedContents = next;
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
        }
    }
}
