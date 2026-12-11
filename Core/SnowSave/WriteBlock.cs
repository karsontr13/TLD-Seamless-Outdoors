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
    // Save data copied on the main thread (memory copies),
    // then turned into text and written on its own thread.
    internal class WriteBlock { public long Key; public float Base0, Stamp0, Melt0; public float[] Base, Stamp, MeltStamp; }
}
