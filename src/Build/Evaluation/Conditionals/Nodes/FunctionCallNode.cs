// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace Microsoft.Build.Evaluation;

/// <summary>
///  The base class for calls to condition functions, such as <c>Exists</c> and <c>HasTrailingSlash</c>.
/// </summary>
/// <remarks>
///  The parser picks the subclass from the function name and the number of arguments. An unknown function name or a
///  wrong number of arguments is reported when the node is evaluated, not when it's parsed. So a call that's never
///  evaluated, such as <c>Foo()</c> in <c>false and Foo()</c>, isn't an error.
/// </remarks>
internal abstract class FunctionCallNode : BooleanExpressionNode
{
}
