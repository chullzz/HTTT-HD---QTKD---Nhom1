namespace Qtkd.Api.Tests.Contracts;

internal static class ContractHttpExtensions
{
    /// <summary>Gửi form tạo Hợp đồng kèm Idempotency-Key; không truyền khóa thì mỗi lần gọi là một lần lưu mới.</summary>
    public static Task<HttpResponseMessage> PostContractAsync(this HttpClient client, MultipartFormDataContent form, Guid? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/contracts") { Content = form };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return client.SendAsync(request);
    }
}
