using System.Collections;

namespace Mutagen.Bethesda.Plugins.Binary.Overlay;

/// <summary>A list read from its end: the footstep lists (FSTS) are stored backwards</summary>
internal sealed class ReversedList<T> : IReadOnlyList<T>
{
    private readonly IReadOnlyList<T> _inner;

    public ReversedList(IReadOnlyList<T> inner)
    {
        _inner = inner;
    }

    public int Count => _inner.Count;

    public T this[int index] => _inner[_inner.Count - 1 - index];

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = _inner.Count - 1; i >= 0; i--)
        {
            yield return _inner[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
