using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LanqiaoPlay
{
    public class ApiException : Exception
    {
        public int Status { get; private set; }
        public ApiException(string msg, int status = 0) : base(msg) { Status = status; }
    }

    public class UserDto
    {
        public long id { get; set; }
        public string email { get; set; }
        public string nickname { get; set; }
        public string friend_code { get; set; }
        public string created_at { get; set; }
    }
    public class FriendDto
    {
        public long id { get; set; }
        public string email { get; set; }
        public string nickname { get; set; }
        public string friend_code { get; set; }
        public bool online { get; set; }
    }
    public class ReqUserDto
    {
        public long id { get; set; }
        public string email { get; set; }
        public string nickname { get; set; }
        public string friend_code { get; set; }
    }
    public class FriendRequestDto
    {
        public long request_id { get; set; }
        public string created_at { get; set; }
        public ReqUserDto user { get; set; }
    }
    public class FriendsDto
    {
        public List<FriendDto> friends { get; set; }
        public List<FriendRequestDto> incoming { get; set; }
        public List<FriendRequestDto> outgoing { get; set; }
    }
    public class MemberDto
    {
        public long id { get; set; }
        public string nickname { get; set; }
        public string email { get; set; }
        public bool online { get; set; }
        public bool is_host { get; set; }
    }
    public class RoomDto
    {
        public string code { get; set; }
        public string name { get; set; }
        public string game { get; set; }
        public int max_players { get; set; }
        public long host_id { get; set; }
        public string created_at { get; set; }
        public List<MemberDto> members { get; set; }
    }
    public class UpdateDto
    {
        public long id { get; set; }
        public string version { get; set; }
        public string file_name { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }
        public string notes { get; set; }
        public string created_at { get; set; }
        public string url { get; set; }
    }
    public class AuthResp { public string token { get; set; } public UserDto user { get; set; } }
    public class MeResp { public UserDto user { get; set; } public bool smtp { get; set; } }
    public class RoomResp { public RoomDto room { get; set; } }
    public class UpdateResp { public UpdateDto update { get; set; } }
    public class OkResp { public bool ok { get; set; } }

    /// <summary>联机服务端 HTTP 客户端（Authorization: Bearer token）。</summary>
    public class ApiClient
    {
        public string BaseUrl { get { return ServerConfig.Base; } }
        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        private readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public string Token;

        public async Task<T> SendAsync<T>(string method, string path, object body = null)
        {
            using (var req = new HttpRequestMessage(new HttpMethod(method), BaseUrl + path))
            {
                if (!string.IsNullOrEmpty(Token)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Token);
                if (body != null) req.Content = new StringContent(js.Serialize(body), Encoding.UTF8, "application/json");
                HttpResponseMessage resp;
                try { resp = await http.SendAsync(req); }
                catch (Exception ex) { throw new ApiException("网络连接失败，请检查网络后重试（" + ex.Message + "）"); }
                var text = await resp.Content.ReadAsStringAsync();
                if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(Token) && !path.StartsWith("/api/auth/"))
                    throw new ApiException("登录已失效，请重新登录", 401);
                if ((int)resp.StatusCode < 200 || (int)resp.StatusCode >= 300)
                {
                    string msg = null;
                    try
                    {
                        var d = js.Deserialize<Dictionary<string, object>>(text);
                        if (d != null && d.ContainsKey("error") && d["error"] != null) msg = Convert.ToString(d["error"]);
                    }
                    catch { }
                    throw new ApiException(msg ?? ("请求失败（" + (int)resp.StatusCode + "）"), (int)resp.StatusCode);
                }
                if (typeof(T) == typeof(string)) return (T)(object)text;
                try { return js.Deserialize<T>(text); }
                catch { throw new ApiException("服务端返回格式异常"); }
            }
        }
        public Task<T> GetAsync<T>(string path) { return SendAsync<T>("GET", path, null); }
        public Task<T> PostAsync<T>(string path, object body = null) { return SendAsync<T>("POST", path, body ?? new Dictionary<string, object>()); }
        public Task<T> DeleteAsync<T>(string path) { return SendAsync<T>("DELETE", path, null); }
    }
}
