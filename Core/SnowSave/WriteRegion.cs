using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SeamlessOutdoors
{
    internal class WriteRegion
    {
        public string Name, Level, Melt;
        public List<KeyValuePair<string, float>> Items = new List<KeyValuePair<string, float>>();
        public List<WriteBlock> Blocks = new List<WriteBlock>();
        public List<WriteFine> Fine = new List<WriteFine>();
    }
}
