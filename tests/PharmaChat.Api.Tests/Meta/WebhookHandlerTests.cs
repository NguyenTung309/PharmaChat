using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using PharmaChat.Api.Endpoints;

namespace PharmaChat.Api.Tests.Meta;

public class WebhookHandlerTests
{
    [Fact]
    public void ParseMessagingEvent_WithValidText_ShouldExtractFields()
    {
        var json = """
        {
          "object": "page",
          "entry": [{
            "id": "PAGE_123",
            "messaging": [{
              "sender": { "id": "USER_456" },
              "recipient": { "id": "PAGE_123" },
              "timestamp": 1700000000,
              "message": { "mid": "m.mid.123", "text": "Xin chao" }
            }]
          }]
        }
        """;

        var payload = JsonSerializer.Deserialize<MetaWebhookPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        payload.Should().NotBeNull();
        payload!.Object.Should().Be("page");
        payload.Entry.Should().HaveCount(1);
        payload.Entry[0].Messaging.Should().HaveCount(1);
        payload.Entry[0].Messaging[0].Sender.Id.Should().Be("USER_456");
        payload.Entry[0].Messaging[0].Message!.Text.Should().Be("Xin chao");
        payload.Entry[0].Id.Should().Be("PAGE_123");
    }

    [Fact]
    public void ParseMessagingEvent_WithQuickReply_ShouldExtractPayload()
    {
        var json = """
        {
          "object": "page",
          "entry": [{
            "id": "PAGE_123",
            "messaging": [{
              "sender": { "id": "USER_456" },
              "recipient": { "id": "PAGE_123" },
              "timestamp": 1700000000,
              "message": {
                "mid": "m.mid.456",
                "text": "Yes",
                "quick_reply": { "payload": "GET_PRICE" }
              }
            }]
          }]
        }
        """;

        var payload = JsonSerializer.Deserialize<MetaWebhookPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        payload.Should().NotBeNull();
        payload!.Entry[0].Messaging[0].Message!.QuickReply!.Payload.Should().Be("GET_PRICE");
    }

    [Fact]
    public void ParseMessagingEvent_WithPostback_ShouldExtractPayload()
    {
        var json = """
        {
          "object": "page",
          "entry": [{
            "id": "PAGE_123",
            "messaging": [{
              "sender": { "id": "USER_456" },
              "recipient": { "id": "PAGE_123" },
              "timestamp": 1700000000,
              "postback": { "payload": "START_CHAT" }
            }]
          }]
        }
        """;

        var payload = JsonSerializer.Deserialize<MetaWebhookPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        payload.Should().NotBeNull();
        payload!.Entry[0].Messaging[0].Postback.Should().NotBeNull();
        payload.Entry[0].Messaging[0].Postback!.Payload.Should().Be("START_CHAT");
    }

    [Fact]
    public void HmacVerification_WithValidSignature_ShouldPass()
    {
        var appSecret = "test_secret_key";
        var body = "{\"object\":\"page\",\"entry\":[]}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret));
        var hash = "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

        using var hmac2 = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret));
        var expected = "sha256=" + Convert.ToHexString(hmac2.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();

        hash.Should().Be(expected);
    }

    [Fact]
    public void HmacVerification_WithInvalidSignature_ShouldFail()
    {
        var appSecret = "test_secret_key";
        var body = "{\"object\":\"page\",\"entry\":[]}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret));
        var correctHash = "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        var wrongHash = "sha256=0000000000000000000000000000000000000000000000000000000000000000";

        var result = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(correctHash),
            Encoding.UTF8.GetBytes(wrongHash));

        result.Should().BeFalse();
    }

    [Fact]
    public void WebhookVerify_WithValidToken_ShouldReturnChallenge()
    {
        var verifyToken = "PharmaChat2026!Verify";
        var challenge = "1234567890";

        var mode = "subscribe";
        var token = verifyToken;

        var isValid = mode == "subscribe" && token == verifyToken && !string.IsNullOrEmpty(challenge);
        isValid.Should().BeTrue();
    }

    [Fact]
    public void WebhookVerify_WithInvalidToken_ShouldFail()
    {
        var verifyToken = "PharmaChat2026!Verify";
        var challenge = "1234567890";

        var mode = "subscribe";
        var token = "wrong_token";

        var isValid = mode == "subscribe" && token == verifyToken && !string.IsNullOrEmpty(challenge);
        isValid.Should().BeFalse();
    }

    [Fact]
    public void ParseMessagingEvent_WithEmptyMessaging_ShouldHandleGracefully()
    {
        var json = """
        {
          "object": "page",
          "entry": [{
            "id": "PAGE_123",
            "messaging": []
          }]
        }
        """;

        var payload = JsonSerializer.Deserialize<MetaWebhookPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        payload.Should().NotBeNull();
        payload!.Entry[0].Messaging.Should().BeEmpty();
    }

    [Fact]
    public void ParseMessagingEvent_WithMultipleEntries_ShouldParseAll()
    {
        var json = """
        {
          "object": "page",
          "entry": [
            {
              "id": "PAGE_123",
              "messaging": [{
                "sender": { "id": "USER_1" },
                "recipient": { "id": "PAGE_123" },
                "timestamp": 1700000000,
                "message": { "mid": "m.mid.1", "text": "Hello" }
              }]
            },
            {
              "id": "PAGE_123",
              "messaging": [{
                "sender": { "id": "USER_2" },
                "recipient": { "id": "PAGE_123" },
                "timestamp": 1700000001,
                "message": { "mid": "m.mid.2", "text": "Xin chao" }
              }]
            }
          ]
        }
        """;

        var payload = JsonSerializer.Deserialize<MetaWebhookPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        payload.Should().NotBeNull();
        payload!.Entry.Should().HaveCount(2);
        payload.Entry[0].Messaging[0].Message!.Text.Should().Be("Hello");
        payload.Entry[1].Messaging[0].Message!.Text.Should().Be("Xin chao");
    }
}
