using Microsoft.AspNetCore.Authorization;

namespace Qtkd.Api.Identity;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute(string code) : AuthorizeAttribute(code);
