using System.Net.Http.Headers;
using System.Text.Json;
using OrderService.Services;

namespace OrderService.Services
{
    public class ProductClient : IProductClient
    {
        private readonly HttpClient _http;
        public ProductClient(HttpClient http) => _http = http;

        public async Task<ProductDto?> GetProductAsync(int productId, string? token = null)
        {
            if (!string.IsNullOrEmpty(token))
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var resp = await _http.GetAsync($"/api/Products/{productId}");
            if (!resp.IsSuccessStatusCode) return null;
            var stream = await resp.Content.ReadAsStreamAsync();
            var dto = await JsonSerializer.DeserializeAsync<ProductDto>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return dto;
        }
    }
}
