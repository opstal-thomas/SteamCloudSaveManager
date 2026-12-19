using System.Text.Json;

namespace UnityEngine {
    // Test-only substitute for Unity's field-based JSON serializer.
    public static class JsonUtility {
        private static readonly JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };

        public static string ToJson(object value) => JsonSerializer.Serialize(value, options);
        public static T FromJson<T>(string value) => JsonSerializer.Deserialize<T>(value, options);
    }
}
