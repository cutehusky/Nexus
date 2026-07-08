using System;

namespace Nexus.Core.Agent;

public class InvalidToolOperationException(string? message) : InvalidOperationException(message);