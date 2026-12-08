using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Application.Validators;

namespace HigenAbsa.UnitTests.Modules.Inference.Services;

public class HybridLlmAndQuantizationTests
{
    private static PredictionResult SampleNegativePrediction() => new()
    {
        Text = "Đặt áo màu đen size L mà shop giao nhầm màu trắng size M, cổ áo bị bung chỉ.",
        OverallSentiment = new OverallSentiment { Label = "NEG", Score = 0.92f },
        AspectSentiments =
        [
            new AspectSentimentEntry
            {
                Macro = "Fulfillment",
                Micro = "Wrong_Item_Size_Color",
                Sentiment = "NEG",
                Evidence = "giao nhầm màu trắng size M"
            },
            new AspectSentimentEntry
            {
                Macro = "Product",
                Micro = "Defect_Damage",
                Sentiment = "NEG",
                Evidence = "cổ áo bị bung chỉ"
            }
        ]
    };

    private static PredictionResult SamplePositivePrediction() => new()
    {
        Text = "Áo đẹp, vải mát, giao hàng rất nhanh.",
        OverallSentiment = new OverallSentiment { Label = "POS", Score = 0.96f },
        AspectSentiments =
        [
            new AspectSentimentEntry
            {
                Macro = "Product",
                Micro = "Quality_Material",
                Sentiment = "POS",
                Evidence = "vải mát"
            }
        ]
    };

    // -----------------------------------------------------------------------
    // 1. ONNX INT8 Auto-Loader (ModelBundle.ResolveOnnxModelPath)
    // -----------------------------------------------------------------------

    [Fact]
    public void ResolveOnnxModelPath_PrefersInt8_WhenPresentAndEnabled()
    {
        var tmpDir = Directory.CreateTempSubdirectory("higen_onnx_test_");
        try
        {
            File.WriteAllBytes(Path.Combine(tmpDir.FullName, "best_model.onnx"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(tmpDir.FullName, "best_model.int8.onnx"), [4, 5, 6]);

            var options = new AbsaOptions { ModelDir = tmpDir.FullName, PreferQuantizedInt8 = true };
            var (path, precision) = ModelBundle.ResolveOnnxModelPath(options);

            Assert.Equal("INT8", precision);
            Assert.Equal("best_model.int8.onnx", Path.GetFileName(path));
        }
        finally
        {
            tmpDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void ResolveOnnxModelPath_FallsBackToFp32_WhenInt8MissingOrDisabled()
    {
        var tmpDir = Directory.CreateTempSubdirectory("higen_onnx_fp32_");
        try
        {
            File.WriteAllBytes(Path.Combine(tmpDir.FullName, "best_model.onnx"), [1, 2, 3]);

            var (pathWhenMissing, precWhenMissing) = ModelBundle.ResolveOnnxModelPath(
                new AbsaOptions { ModelDir = tmpDir.FullName, PreferQuantizedInt8 = true });
            Assert.Equal("FP32", precWhenMissing);
            Assert.Equal("best_model.onnx", Path.GetFileName(pathWhenMissing));

            File.WriteAllBytes(Path.Combine(tmpDir.FullName, "best_model.int8.onnx"), [4, 5, 6]);
            var (pathWhenDisabled, precWhenDisabled) = ModelBundle.ResolveOnnxModelPath(
                new AbsaOptions { ModelDir = tmpDir.FullName, PreferQuantizedInt8 = false });
            Assert.Equal("FP32", precWhenDisabled);
            Assert.Equal("best_model.onnx", Path.GetFileName(pathWhenDisabled));
        }
        finally
        {
            tmpDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void ResolveOnnxModelPath_HonorsExplicitModelFileName()
    {
        var options = new AbsaOptions
        {
            ModelDir = "/models",
            PreferQuantizedInt8 = false,
            ModelFileName = "custom_v9_int8.onnx"
        };

        var (path, precision) = ModelBundle.ResolveOnnxModelPath(options);
        Assert.Equal("INT8", precision);
        Assert.Equal("custom_v9_int8.onnx", Path.GetFileName(path));
    }

    // -----------------------------------------------------------------------
    // 2. Hybrid LLM Reply Service (Gemini, OpenAI, Selective Trigger, Fallback)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task HybridLlm_ReturnsContextualFallback_WhenDisabledOrMissingApiKey()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var svc = new HybridLlmReplyService(
            new HttpClient(handler),
            new LlmReplyOptions { Enabled = false, ApiKey = "", MaxReplyLength = 480 },
            NullLogger<HybridLlmReplyService>.Instance);

        var (insight, usedLlm) = await svc.EnhanceInsightAsync(
            SampleNegativePrediction(),
            customerName: "Minh Anh",
            productName: "Áo Polo HIGEN");

        Assert.False(usedLlm);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal("contextual_template", insight.Source);
        Assert.Contains("Minh Anh", insight.SuggestedSellerResponse);
        Assert.Contains("Áo Polo HIGEN", insight.SuggestedSellerResponse);
        Assert.Contains("giao nhầm màu trắng size M", insight.SuggestedSellerResponse);
        Assert.True(insight.SuggestedSellerResponse.Length <= 480);
    }

    [Fact]
    public async Task HybridLlm_SkipsPositiveReview_WhenOnlyForNegativeOrMixedEnabled()
    {
        var geminiBody = """
        {
          "candidates": [{
            "content": {
              "parts": [{
                "text": "{\"customer_insight\":\"Khách khen vải mát.\",\"root_cause\":\"Chất lượng tốt.\",\"business_recommendation\":\"Duy trì.\",\"suggested_seller_response\":\"Cảm ơn bạn đã ủng hộ HIGEN ạ!\"}"
              }]
            }
          }]
        }
        """;

        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(geminiBody, Encoding.UTF8, "application/json")
        });

        var svc = new HybridLlmReplyService(
            new HttpClient(handler),
            new LlmReplyOptions
            {
                Enabled = true,
                Provider = "Gemini",
                ApiKey = "test-key",
                OnlyForNegativeOrMixed = true
            },
            NullLogger<HybridLlmReplyService>.Instance);

        var (_, usedForPos) = await svc.EnhanceInsightAsync(SamplePositivePrediction(), forceLlm: false);
        Assert.False(usedForPos);
        Assert.Equal(0, handler.CallCount);

        var (forcedInsight, usedWhenForced) = await svc.EnhanceInsightAsync(SamplePositivePrediction(), forceLlm: true);
        Assert.True(usedWhenForced);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("hybrid_llm:gemini", forcedInsight.Source);
    }

    [Fact]
    public async Task HybridLlm_ParsesGeminiResponse_AndEnforcesShopeeLengthLimit()
    {
        var veryLongReply = string.Join(" ", Enumerable.Repeat("Shop thành thật xin lỗi bạn về sự cố giao nhầm mẫu áo và cam kết đổi mới miễn phí.", 10));
        var innerJson = $$"""
        {
          "customer_insight": "Khách hàng nhận sai mẫu size và áo bị bung chỉ ở cổ.",
          "root_cause": "Khâu đóng gói kiểm soát sai phân loại và bỏ sót lỗi may.",
          "business_recommendation": "Bổ sung bước quét mã SKU và kiểm tra đường may trước khi đóng hộp.",
          "suggested_seller_response": "{{veryLongReply}}"
        }
        """;
        var geminiBody = System.Text.Json.JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { content = new { parts = new[] { new { text = innerJson } } } }
            }
        });

        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(geminiBody, Encoding.UTF8, "application/json")
        });

        var svc = new HybridLlmReplyService(
            new HttpClient(handler),
            new LlmReplyOptions
            {
                Enabled = true,
                Provider = "Gemini",
                ApiKey = "fake-gemini-key",
                Model = "gemini-2.0-flash",
                MaxReplyLength = 300
            },
            NullLogger<HybridLlmReplyService>.Instance);

        var (insight, usedLlm) = await svc.EnhanceInsightAsync(SampleNegativePrediction(), customerName: "Lan");

        Assert.True(usedLlm);
        Assert.Equal("hybrid_llm:gemini", insight.Source);
        Assert.Contains("đóng gói", insight.RootCause);
        Assert.Contains("SKU", insight.BusinessRecommendation);
        Assert.True(insight.SuggestedSellerResponse.Length <= 300);
        Assert.EndsWith("...", insight.SuggestedSellerResponse);
    }

    [Fact]
    public async Task HybridLlm_ParsesOpenAiCompatibleResponse_WithMarkdownFences()
    {
        var fencedContent = """
        ```json
        {
          "customer_insight": "Khách phàn nàn giao nhầm size M màu trắng và cổ áo bung chỉ.",
          "root_cause": "Sai sót soạn hàng và QC sản phẩm.",
          "business_recommendation": "Liên hệ đổi đúng áo đen size L miễn phí vận chuyển.",
          "suggested_seller_response": "Chào bạn, HIGEN rất xin lỗi vì đã giao nhầm áo màu trắng size M và sản phẩm bị bung chỉ cổ. Bạn nhắn tin giúp shop để shop đổi ngay áo đen size L mới và chịu 100% phí vận chuyển nhé!"
        }
        ```
        """;
        var openAiBody = System.Text.Json.JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new { message = new { content = fencedContent } }
            }
        });

        HttpRequestMessage? capturedReq = null;
        var handler = new StubHttpHandler(req =>
        {
            capturedReq = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(openAiBody, Encoding.UTF8, "application/json")
            };
        });

        var svc = new HybridLlmReplyService(
            new HttpClient(handler),
            new LlmReplyOptions
            {
                Enabled = true,
                Provider = "OpenAI",
                BaseUrl = "http://localhost:11434",
                ApiKey = "ollama",
                Model = "qwen2.5:7b"
            },
            NullLogger<HybridLlmReplyService>.Instance);

        var (insight, usedLlm) = await svc.EnhanceInsightAsync(SampleNegativePrediction());

        Assert.True(usedLlm);
        Assert.Equal("hybrid_llm:openai", insight.Source);
        Assert.Contains("áo đen size L", insight.SuggestedSellerResponse);
        Assert.NotNull(capturedReq);
        Assert.Equal("http://localhost:11434/v1/chat/completions", capturedReq!.RequestUri!.ToString());
        Assert.Equal("Bearer", capturedReq.Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task HybridLlm_FallsBackGracefully_WhenProviderReturnsHttp500()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var svc = new HybridLlmReplyService(
            new HttpClient(handler),
            new LlmReplyOptions
            {
                Enabled = true,
                Provider = "Gemini",
                ApiKey = "fake-key"
            },
            NullLogger<HybridLlmReplyService>.Instance);

        var (insight, usedLlm) = await svc.EnhanceInsightAsync(SampleNegativePrediction());

        Assert.False(usedLlm);
        Assert.False(string.IsNullOrWhiteSpace(insight.SuggestedSellerResponse));
        Assert.DoesNotContain("hybrid_llm:", insight.Source);
    }

    [Fact]
    public void GenerateReplyRequestValidator_ValidatesPayloadCorrectly()
    {
        var validator = new GenerateReplyRequestValidator();

        Assert.False(validator.Validate(new GenerateReplyRequest { Text = "   " }).IsValid);
        Assert.False(validator.Validate(new GenerateReplyRequest { Text = "Hàng đẹp", Rating = 6 }).IsValid);
        Assert.False(validator.Validate(new GenerateReplyRequest { Text = "Hàng đẹp", Rating = 0 }).IsValid);
        Assert.True(validator.Validate(new GenerateReplyRequest
        {
            Text = "Giao hàng chậm nhưng chất lượng tốt",
            CustomerName = "Nam",
            ProductName = "Tai nghe X",
            Rating = 4
        }).IsValid);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(request));
        }
    }
}
