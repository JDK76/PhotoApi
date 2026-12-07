namespace PhotoApi.Security;

/// <summary>Allows an endpoint to be reached from outside RFC1918 IPv4 networks.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, Inherited = true)]
public sealed class AllowPublicAttribute : Attribute;
