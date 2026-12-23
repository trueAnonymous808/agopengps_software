using AgLibrary.Settings;
using AgOpenGPS.Properties;
using NUnit.Framework;
using System.IO;

namespace AgOpenGPS.Tests
{
    /// <summary>A value only being tried out (fully automatic tuning, pass by pass) never gets into the profile's file.</summary>
    public class HeldBackSettingTests
    {
        [Test]
        public void WhateverSavesMeanwhile_TheFileKeepsTheOldValue()
        {
            string file = Path.Combine(TestContext.CurrentContext.WorkDirectory, "held-back.xml");
            var tool = new ToolSettings { setMpc_Calm = 8, setMpc_HorizonS = 3.5, set_youSkipWidth = 4 };
            tool.HoldBack(nameof(tool.setMpc_Calm), 7);

            XmlSettingsHandler.SaveXMLFile(file, tool.AsSaved());
            var read = new ToolSettings();
            Assert.That(XmlSettingsHandler.LoadXMLFile(file, read), Is.EqualTo(LoadResult.Ok));
            File.Delete(file);

            Assert.That(read.setMpc_Calm, Is.EqualTo(7));
            Assert.That(read.setMpc_HorizonS, Is.EqualTo(3.5));
            Assert.That(read.set_youSkipWidth, Is.EqualTo(4), "the rest as it is");
            Assert.That(tool.setMpc_Calm, Is.EqualTo(8), "it drives on with the one being tried");
        }

        [Test]
        public void SetByHandOverIt_TheDriversValueIsSaved()
        {
            var tool = new ToolSettings { setMpc_HorizonS = 3.5 };
            tool.HoldBack(nameof(tool.setMpc_HorizonS), 3);
            tool.setMpc_HorizonS = 4.5;
            Assert.That(tool.AsSaved().setMpc_HorizonS, Is.EqualTo(4.5));
        }

        [Test]
        public void TheTryingOver_TheOutcomeIsSaved()
        {
            var tool = new ToolSettings { setApp_Curve = 6 };
            tool.HoldBack(nameof(tool.setApp_Curve), 5);
            tool.HoldBack(null, 0);
            Assert.That(tool.AsSaved().setApp_Curve, Is.EqualTo(6));
        }
    }
}
