using NetScope.Backend.Api.Common;
using NetScope.Backend.Api.Controllers;
using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Security.Claims;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotAccountControllerTests
{
    private static (
        BotAccountController Controller,
        Mock<IUserRepository> UserRepo,
        Mock<IBotAccountRepository> BotAccountRepo,
        Mock<IBotLinkTokenRepository> TokenRepo,
        Mock<IBotNotificationRepository> NotificationRepo) CreateController(
            string? userIdClaim = "42",
            string? botUsername = "NetScopeBot")
    {
        var userRepo = new Mock<IUserRepository>();
        var botAccountRepo = new Mock<IBotAccountRepository>();
        var tokenRepo = new Mock<IBotLinkTokenRepository>();
        var notificationRepo = new Mock<IBotNotificationRepository>();
        var tx = new Mock<IBotIntegrationTransaction>();

        botAccountRepo.Setup(r => r.BeginUserSyncTransactionAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(tx.Object);

        var service = new BotIntegrationService(
            userRepo.Object,
            botAccountRepo.Object,
            tokenRepo.Object,
            notificationRepo.Object,
            BotOptions.ValidateAndNormalize(5, botUsername));

        var controller = new BotAccountController(service);

        var claims = new List<Claim>();
        if (userIdClaim is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userIdClaim));
            claims.Add(new Claim(ClaimTypes.Name, "user42"));
            claims.Add(new Claim(ClaimTypes.Role, "User"));
        }

        var identity = new ClaimsIdentity(claims, userIdClaim is not null ? "TestAuth" : null);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        return (controller, userRepo, botAccountRepo, tokenRepo, notificationRepo);
    }

    [Fact]
    public async Task Endpoints_WithoutUserIdClaim_Return401Unauthorized()
    {
        var (controller, _, _, _, _) = CreateController(userIdClaim: null);

        Assert.IsType<UnauthorizedResult>((await controller.CreateLinkToken(CancellationToken.None)).Result);
        Assert.IsType<UnauthorizedResult>((await controller.GetStatus(CancellationToken.None)).Result);
        Assert.IsType<UnauthorizedResult>((await controller.UpdateNotifications(new UpdateBotNotificationsDto { IsEnabled = false }, CancellationToken.None)).Result);
        Assert.IsType<UnauthorizedResult>(await controller.Unlink(CancellationToken.None));
    }

    [Fact]
    public async Task CreateLinkToken_ValidUser_Returns201WithTokenAndDeepLink_UsingOnlyClaimUserId()
    {
        var (controller, userRepo, botAccountRepo, _, _) = CreateController(userIdClaim: "42");
        userRepo.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 42, Username = "u42", PasswordHash = "h", RoleId = 2 });

        var actionResult = await controller.CreateLinkToken(CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(actionResult.Result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);

        var dto = Assert.IsType<BotLinkTokenResponseDto>(objectResult.Value);
        Assert.False(string.IsNullOrWhiteSpace(dto.Token));
        Assert.Equal($"https://t.me/NetScopeBot?start={dto.Token}", dto.DeepLink);

        userRepo.Verify(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()), Times.Once);
        userRepo.Verify(r => r.GetByIdAsync(It.Is<int>(id => id != 42), It.IsAny<CancellationToken>()), Times.Never);
        botAccountRepo.Verify(r => r.BeginUserSyncTransactionAsync(42, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStatus_UnlinkedUser_Returns200WithIsLinkedFalse()
    {
        var (controller, userRepo, botAccountRepo, _, _) = CreateController(userIdClaim: "42");
        userRepo.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 42, Username = "u42", PasswordHash = "h", RoleId = 2 });
        botAccountRepo.Setup(r => r.GetByUserIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BotAccount?)null);

        var actionResult = await controller.GetStatus(CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        var dto = Assert.IsType<BotAccountStatusDto>(okResult.Value);
        Assert.False(dto.IsLinked);
        Assert.Null(dto.BotUsername);
        Assert.False(dto.IsNotificationsEnabled);
        Assert.Null(dto.LinkedAt);
    }

    [Fact]
    public async Task UpdateNotifications_NoActiveBinding_Returns404ProblemDetails()
    {
        var (controller, userRepo, botAccountRepo, _, _) = CreateController(userIdClaim: "42");
        userRepo.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 42, Username = "u42", PasswordHash = "h", RoleId = 2 });
        botAccountRepo.Setup(r => r.GetByUserIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BotAccount?)null);

        var actionResult = await controller.UpdateNotifications(new UpdateBotNotificationsDto { IsEnabled = false }, CancellationToken.None);

        var objectResult = Assert.IsType<ObjectResult>(actionResult.Result);
        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);

        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(ApiErrorCodes.BotAccountNotFound, problem.Extensions["code"]);
    }

    [Fact]
    public async Task Unlink_ActiveBinding_Returns204NoContent()
    {
        var (controller, userRepo, botAccountRepo, _, _) = CreateController(userIdClaim: "42");
        userRepo.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 42, Username = "u42", PasswordHash = "h", RoleId = 2 });
        botAccountRepo.Setup(r => r.GetByUserIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BotAccount { Id = 9, UserId = 42, BotUserId = 100L, BotChatId = 200L });

        var result = await controller.Unlink(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
    }
}
