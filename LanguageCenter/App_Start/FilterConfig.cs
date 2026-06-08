using System.Web;
using System.Web.Mvc;

namespace LanguageCenter
{
    public class FilterConfig
    {
        public static void RegisterGlobalFilters(GlobalFilterCollection filters)
        {
            // Hiển thị trang Error.cshtml khi có exception không được catch
            filters.Add(new HandleErrorAttribute());

            // Ghi log lỗi ra file (tùy chọn)
            // filters.Add(new LogErrorAttribute());
        }
    }

    /// <summary>
    /// Custom error filter: log lỗi ra Debug output, hiển thị Error view thân thiện
    /// </summary>
    public class CustomHandleErrorAttribute : HandleErrorAttribute
    {
        public override void OnException(ExceptionContext filterContext)
        {
            if (!filterContext.ExceptionHandled && !filterContext.HttpContext.IsCustomErrorEnabled)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[ERROR] {filterContext.Controller?.GetType().Name} - " +
                    $"{filterContext.Exception?.Message}");
            }
            base.OnException(filterContext);
        }
    }
}
