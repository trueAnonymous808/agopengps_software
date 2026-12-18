using AgLibrary.Logging;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace AgLibrary.Settings
{
    public enum LoadResult { Ok, MissingFile, Failed };

    public static class XmlSettingsHandler
    {
        public static LoadResult LoadXMLFile(string filePath, object obj)
        {
            return LoadXMLFile(filePath, obj, out _);
        }

        /// <param name="readToEnd">true when the whole file was read: a Failed result then means only some field
        /// values did not parse (the rest loaded); false when the file could not be read (missing, cut off, locked)</param>
        public static LoadResult LoadXMLFile(string filePath, object obj, out bool readToEnd)
        {
            readToEnd = false;
            bool Errors = false;
            // Last setting name seen, so a file-level failure can say where it stopped
            string lastField = "";
            try
            {
                if (!File.Exists(filePath))
                {
                    return LoadResult.MissingFile;
                }

                using (XmlTextReader reader = new XmlTextReader(filePath))
                {
                    string name = "";
                    while (reader.Read())
                    {
                        switch (reader.NodeType)
                        {
                            case XmlNodeType.Element:
                                if (reader.Name == "setting")
                                {
                                    name = reader.GetAttribute("name");
                                    lastField = name ?? "";
                                }
                                else if (reader.Name == "value")
                                {
                                    if (!string.IsNullOrEmpty(name))
                                    {
                                        var pinfo = obj.GetType().GetField(name);
                                        if (pinfo != null)
                                        {
                                            string rawValue = null;
                                            try
                                            {
                                                SetFieldValue(pinfo, reader, obj, out rawValue);
                                            }
                                            catch (Exception ex)
                                            {
                                                if (Debugger.IsAttached)
                                                    throw;// Re-throws the original exception
                                                Errors = true;
                                                LogLoadError($"XML field '{name}' in '{filePath}' (type {pinfo.FieldType.Name}, raw value '{OneLine(rawValue, 200)}', line {reader.LineNumber}): {DescribeException(ex)}");
                                            }
                                        }
                                    }
                                }
                                break;

                            case XmlNodeType.EndElement:
                                break;
                        }
                    }
                    // a parse error inside a value is caught as a field error and leaves the reader in the Error state,
                    // whose next Read() just returns false: only a real end of file counts as read to the end
                    readToEnd = reader.ReadState == ReadState.EndOfFile;
                    reader.Close();
                }
            }
            catch (Exception ex)
            {
                if (Debugger.IsAttached)
                    throw;// Re-throws the original exception
                Errors = true;
                LogLoadError($"XML file '{filePath}' could not be read completely (last field '{lastField}'): {DescribeException(ex)}");
            }
            return Errors ? LoadResult.Failed : LoadResult.Ok;
        }

        /// <summary>
        /// Writes one load error line to the events log. The log is line based, so the text is kept on one line.
        /// </summary>
        private static void LogLoadError(string message)
        {
            Log.EventWriter("XML load error: " + OneLine(message, 1000));
        }

        /// <summary>
        /// Full description of an exception and its inner exceptions, on one line, including the HResult
        /// (e.g. 0x80070020 = file in use by another process).
        /// </summary>
        private static string DescribeException(Exception ex)
        {
            var sb = new StringBuilder();
            int depth = 0;
            for (Exception e = ex; e != null && depth < 5; e = e.InnerException, depth++)
            {
                if (depth > 0) sb.Append(" <- inner: ");
                sb.Append(e.GetType().FullName).Append(": ").Append(OneLine(e.Message, 300));
                sb.Append(" (HResult 0x").Append(e.HResult.ToString("X8", CultureInfo.InvariantCulture)).Append(')');

                if (e is XmlException xml)
                    sb.Append(" [XML line ").Append(xml.LineNumber).Append(", position ").Append(xml.LinePosition).Append(']');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Replaces line breaks with spaces and shortens long text. Null becomes "&lt;null&gt;".
        /// </summary>
        private static string OneLine(string text, int maxLength)
        {
            if (text == null) return "<null>";
            string single = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return single.Length > maxLength ? single.Substring(0, maxLength) + "..." : single;
        }

        private static bool SetFieldValue(FieldInfo pinfo, XmlTextReader reader, object obj, out string rawValue)
        {
            Type fieldType = pinfo.FieldType;
            // Read string values
            string value = reader.ReadString();
            rawValue = value;

            if (fieldType == typeof(string))
            {
                pinfo.SetValue(obj, value);
            }
            else if (fieldType.IsEnum) // Handle Enums
            {
                var enumValue = Enum.Parse(fieldType, value, ignoreCase: true);
                pinfo.SetValue(obj, enumValue);
            }
            else if (fieldType.IsPrimitive || fieldType == typeof(decimal))
            {
                object parsedValue = Convert.ChangeType(value, fieldType, CultureInfo.InvariantCulture);
                pinfo.SetValue(obj, parsedValue);
            }
            else if (fieldType == typeof(Color))
            {
                var parts = value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3 && parseInvariantCulture(parts[0], out int r) && parseInvariantCulture(parts[1], out int g) && parseInvariantCulture(parts[2], out int b))
                {
                    pinfo.SetValue(obj, Color.FromArgb(r, g, b));
                }
            }
            else if (fieldType == typeof(Point))
            {
                var parts = value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parseInvariantCulture(parts[0], out int x) && parseInvariantCulture(parts[1], out int y))
                {
                    pinfo.SetValue(obj, new Point(x, y));
                }
            }
            else if (fieldType == typeof(Size))
            {
                var parts = value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parseInvariantCulture(parts[0], out int width) && parseInvariantCulture(parts[1], out int height))
                {
                    pinfo.SetValue(obj, new Size(width, height));
                }
            }
            else if (typeof(IEnumerable).IsAssignableFrom(fieldType) && (fieldType.IsGenericType || fieldType.IsArray))
            {
                Type itemType;

                if (fieldType.IsGenericType) // For generic collections like List<T>
                    itemType = fieldType.GetGenericArguments()[0];
                else if (fieldType.IsArray) // For arrays like T[]
                    itemType = fieldType.GetElementType();
                else
                {
                    throw new NotSupportedException($"Unsupported collection type: {fieldType}");
                }

                // Deserialize XML into the custom object
                var serializer = new XmlSerializer(typeof(List<>).MakeGenericType(itemType));
                var list = serializer.Deserialize(reader);

                if (fieldType.IsArray) // Convert List<T> to T[] for arrays
                {
                    var array = ((IEnumerable)list).Cast<object>().ToArray();
                    pinfo.SetValue(obj, Array.CreateInstance(itemType, array.Length));
                    Array.Copy(array, (Array)pinfo.GetValue(obj), array.Length);
                }
                else // Directly assign the List<T>
                {
                    pinfo.SetValue(obj, list);
                }
            }
            else if (fieldType.IsClass)
            {
                try
                {
                    if (reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement)
                    {
                        string innerXml = reader.ReadOuterXml().Trim();
                        innerXml = innerXml.Replace(">True<", ">true<").Replace(">False<", ">false<");

                        if (!string.IsNullOrEmpty(innerXml))
                        {
                            using (StringReader stringReader = new StringReader(innerXml))
                            {
                                var serializer = new XmlSerializer(fieldType);
                                object nestedObj = serializer.Deserialize(stringReader);
                                pinfo.SetValue(obj, nestedObj);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                }
            }

            else
            {
                if (Debugger.IsAttached)
                    throw new ArgumentException("type not found");
                return false;
            }
            return true;
        }

        private static bool parseInvariantCulture(string value, out int outValue)
        {
            return int.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out outValue);
        }

        public static void SaveXMLFile(string filePath, object obj)
        {
            try
            {
                var dirName = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dirName) && !Directory.Exists(dirName))
                {
                    Directory.CreateDirectory(dirName);
                }

                // written through to the disk: a tractor is often switched off by the key right after a save
                using (FileStream tmpStream = new FileStream(filePath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
                using (XmlTextWriter xml = new XmlTextWriter(tmpStream, Encoding.UTF8)
                {
                    Formatting = Formatting.Indented,
                    Indentation = 4
                })
                {
                    xml.WriteStartDocument();

                    // Start the root element
                    xml.WriteStartElement("configuration");
                    xml.WriteStartElement("userSettings");
                    xml.WriteStartElement(obj.ToString());

                    foreach (var fld in obj.GetType().GetFields())
                    {
                        var value = fld.GetValue(obj);
                        var fieldType = value.GetType();

                        // Start a "setting" element
                        xml.WriteStartElement("setting");

                        // Add attributes to the "setting" element
                        xml.WriteAttributeString("name", fld.Name);

                        if ((fieldType.IsClass && fieldType != typeof(string)) || (typeof(IEnumerable).IsAssignableFrom(fieldType) && (fieldType.IsGenericType || fieldType.IsArray)))
                        {
                            //classes, arrays and lists
                            xml.WriteAttributeString("serializeAs", "Xml");

                            // Write the serialized object to a nested "value" element
                            xml.WriteStartElement("value");

                            var serializer = new XmlSerializer(fieldType);
                            serializer.Serialize(xml, value);

                            xml.WriteEndElement(); // value
                        }
                        else
                        {
                            xml.WriteAttributeString("serializeAs", "String");

                            if (value is Point pointValue)
                            {
                                xml.WriteElementString("value", $"{pointValue.X.ToString(CultureInfo.InvariantCulture)}, {pointValue.Y.ToString(CultureInfo.InvariantCulture)}");
                            }
                            else if (value is Size sizeValue)
                            {
                                xml.WriteElementString("value", $"{sizeValue.Width.ToString(CultureInfo.InvariantCulture)}, {sizeValue.Height.ToString(CultureInfo.InvariantCulture)}");
                            }
                            else if (value is Color dd)
                            {
                                xml.WriteElementString("value", $"{dd.R.ToString(CultureInfo.InvariantCulture)}, {dd.G.ToString(CultureInfo.InvariantCulture)}, {dd.B.ToString(CultureInfo.InvariantCulture)}");
                            }
                            else
                            {
                                // Write primitive types or strings
                                string stringValue = Convert.ToString(value, CultureInfo.InvariantCulture);
                                xml.WriteElementString("value", stringValue);
                            }
                        }

                        xml.WriteEndElement(); // setting
                    }

                    // Close all open elements
                    xml.WriteEndElement(); // AgOpenGPS.Properties.Settings
                    xml.WriteEndElement(); // userSettings
                    xml.WriteEndElement(); // configuration

                    // End the document
                    xml.WriteEndDocument();
                    xml.Flush();
                    tmpStream.Flush(true);
                }

                // swapped in one step (deleting first left no file at all if the power went in between: every setting
                // back to its default)
                try
                {
                    if (File.Exists(filePath))
                        File.Replace(filePath + ".tmp", filePath, null);
                    else
                        File.Move(filePath + ".tmp", filePath);
                }
                catch (IOException)
                {
                    // e.g. a virus scanner holding the file: fall back to a plain overwrite
                    File.Copy(filePath + ".tmp", filePath, true);
                    File.Delete(filePath + ".tmp");
                }
            }
            catch (Exception ex)
            {
                Log.EventWriter("Exception saving XML file" + ex.ToString());
            }
        }
    }
}
