// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Moq;
using Umbraco.Cms.Api.Management.Controllers.Document;
using Umbraco.Community.DocTypeRules.BackOffice.Creation;

namespace Umbraco.Community.DocTypeRules.BackOffice.Tests.Creation;

/// <summary>
/// Tests for <see cref="RequestMovingPageAccessor"/>.
/// </summary>
[TestFixture]
public sealed class RequestMovingPageAccessorTests
{
    private static readonly Guid Page = Guid.NewGuid();

    /// <summary>
    /// On Umbraco's move endpoint the moving page is the id in the route.
    /// </summary>
    [Test]
    public void On_the_move_endpoint_the_page_is_the_id_in_the_route() =>
        Assert.That(KeyFor(Request(typeof(MoveDocumentController), Page.ToString())), Is.EqualTo(Page));

    /// <summary>
    /// Another endpoint with an id in its route moves nothing. Copying a page is such an endpoint, and its page counts.
    /// </summary>
    [Test]
    public void On_another_endpoint_there_is_no_moving_page() =>
        Assert.That(KeyFor(Request(typeof(CopyDocumentController), Page.ToString())), Is.Null);

    /// <summary>
    /// Without a request, an endpoint or a usable id there is no moving page.
    /// </summary>
    [Test]
    public void Without_a_request_or_an_id_there_is_no_moving_page() =>
        Assert.Multiple(() =>
        {
            Assert.That(KeyFor(null), Is.Null);
            Assert.That(KeyFor(new DefaultHttpContext()), Is.Null);
            Assert.That(KeyFor(Request(typeof(MoveDocumentController), null)), Is.Null);
            Assert.That(KeyFor(Request(typeof(MoveDocumentController), "x")), Is.Null);
        });

    private static Guid? KeyFor(HttpContext? context) =>
        new RequestMovingPageAccessor(Mock.Of<IHttpContextAccessor>(a => a.HttpContext == context)).MovingPageKey;

    private static DefaultHttpContext Request(Type controller, string? id)
    {
        var context = new DefaultHttpContext();
        var descriptor = new ControllerActionDescriptor { ControllerTypeInfo = controller.GetTypeInfo() };
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(descriptor), null));
        context.Request.RouteValues["id"] = id;
        return context;
    }
}
