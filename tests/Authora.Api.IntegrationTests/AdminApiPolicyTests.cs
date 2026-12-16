// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Reflection;

using Authora.Api.Authorization;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that every admin endpoint requires the admin API policy, and with it an admin role, so a new or changed endpoint
///     cannot be left open by accident.
/// </summary>
public sealed class AdminApiPolicyTests
{
    // Returns only the caller's own User, so a User without an admin role can see that they have none.
    private const string ActionWithoutRole = "MeController.Get";

    public static TheoryData<string> AdminActions()
    {
        var data = new TheoryData<string>();

        foreach (var (controller, action) in GetAdminActions())
        {
            data.Add($"{controller.Name}.{action.Name}");
        }

        return data;
    }

    [Fact]
    public void AdminControllersExist()
    {
        Assert.NotEmpty(GetAdminActions());
    }

    [Theory]
    [MemberData(nameof(AdminActions))]
    public void AdminAction_RequiresAdminApiPolicy(string actionName)
    {
        var (controller, action) = GetAdminActions().Single(x => $"{x.Controller.Name}.{x.Action.Name}" == actionName);

        var expected = actionName == ActionWithoutRole ? AuthorizationPolicies.AdminToken : AuthorizationPolicies.AdminApi;

        Assert.Equal(expected, Assert.Single(controller.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.False(controller.IsDefined(typeof(AllowAnonymousAttribute)));
        Assert.False(action.IsDefined(typeof(AllowAnonymousAttribute)));
    }

    private static List<(Type Controller, MethodInfo Action)> GetAdminActions()
    {
        return typeof(AuthorizationPolicies).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .Where(type => type.GetCustomAttribute<RouteAttribute>()?.Template.StartsWith("api/", StringComparison.Ordinal) == true)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => method.IsDefined(typeof(HttpMethodAttribute), inherit: true))
                .Select(action => (controller, action)))
            .ToList();
    }
}
