using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>A reusable list of views: <see cref="Begin"/>, take with <see cref="Next"/>, <see cref="End"/> hides the rest.</summary>
    internal sealed class UiPool<T> where T : Component
    {
        private readonly List<T> items = new List<T>();
        private readonly Func<T> make;
        private int used;

        public UiPool(Func<T> make)
        {
            this.make = make;
        }

        public int Count => used;

        public T this[int i] => items[i];

        public void Begin() => used = 0;

        public T Next()
        {
            if (used == items.Count)
            {
                items.Add(make());
            }
            T item = items[used++];
            if (!item.gameObject.activeSelf)
            {
                item.gameObject.SetActive(true);
            }
            return item;
        }

        public void End()
        {
            for (int i = used; i < items.Count; i++)
            {
                if (items[i].gameObject.activeSelf)
                {
                    items[i].gameObject.SetActive(false);
                }
            }
        }
    }
}
