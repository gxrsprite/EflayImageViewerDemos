
public class MessageResponse<T>
{
    public T Data { get; set; }
    public int ErrorCode { get; set; }
    public string ErrorMessage { get; set; }
}