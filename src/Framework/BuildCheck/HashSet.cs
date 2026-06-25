// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Generic;

namespace Microsoft.Build.Experimental.BuildCheck;

internal static class HashSet
{
    public static HashSet<T> Create<T>(int capacity)
        => Create<T>(capacity, comparer: null);

    public static HashSet<T> Create<T>(IEqualityComparer<T> comparer)
        => Create(capacity: 0, comparer);

    public static HashSet<T> Create<T>(int capacity, IEqualityComparer<T>? comparer)
#if NETSTANDARD2_0
        => new(comparer);
#else
        => new(capacity, comparer);
#endif
}
