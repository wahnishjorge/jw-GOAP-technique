using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoapSystem
{
    // Remembers each GOAP data asset's position on the node graph canvas. The graph is
    // project-wide (assets are shared across agents), so this is one project-wide layout asset
    // rather than something stored per-agent or on the assets themselves. Auto-created by
    // GoapGraphView the first time the node editor is opened.
    public class GoapGraphLayout : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string guid;
            public float x;
            public float y;
        }

        [SerializeField] List<Entry> entries = new();

        public bool TryGetPosition(string guid, out Vector2 position)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].guid == guid)
                {
                    position = new Vector2(entries[i].x, entries[i].y);
                    return true;
                }
            }
            position = default;
            return false;
        }

        public void SetPosition(string guid, Vector2 position)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].guid == guid)
                {
                    var e = entries[i];
                    e.x = position.x;
                    e.y = position.y;
                    entries[i] = e;
                    return;
                }
            }
            entries.Add(new Entry { guid = guid, x = position.x, y = position.y });
        }

        public void Remove(string guid)
        {
            entries.RemoveAll(e => e.guid == guid);
        }
    }
}
