namespace Mowared.Application;

/// <summary>The item does not exist, or belongs to another contractor. Callers cannot tell which.</summary>
public sealed class NotFoundException(string what) : Exception($"{what} was not found.");

/// <summary>The request was valid, but something changed first. Reload and look again.</summary>
public sealed class ConflictException(string message) : Exception(message);
