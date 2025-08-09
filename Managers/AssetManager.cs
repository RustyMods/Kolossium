using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Kolossium.Managers;

public static class AssetManager
{
    private static readonly Dictionary<string, AssetBundle> m_assetBundles = new();

    public static AssetBundle GetAssetBundle(string fileName)
    {
        if (m_assetBundles.TryGetValue(fileName, out AssetBundle bundle)) return bundle;
        Assembly execAssembly = Assembly.GetExecutingAssembly();
        string resourceName = execAssembly.GetManifestResourceNames().Single(str => str.EndsWith(fileName));
        using Stream? stream = execAssembly.GetManifestResourceStream(resourceName);
        bundle = AssetBundle.LoadFromStream(stream);
        m_assetBundles[fileName] = bundle;
        return bundle;
    }
}