using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 视觉树遍历与辅助扩展方法.
/// </summary>
public static class VisualTreeHelperExtensions
{
    /// <summary>
    /// Gets the implementation root of the Control.
    /// </summary>
    /// <param name="dependencyObject">The DependencyObject.</param>
    /// <returns>Returns the implementation root or null.</returns>
    public static FrameworkElement? GetImplementationRoot(DependencyObject dependencyObject)
    {
        return VisualTreeHelper.GetChildrenCount(dependencyObject) == 1
            ? VisualTreeHelper.GetChild(dependencyObject, 0) as FrameworkElement
            : null;
    }

    extension(Control control)
    {
        /// <summary>
        /// 获取控件模板根上指定名称的视觉状态组.
        /// </summary>
        public VisualStateGroup? GetVisualStateGroup(string groupName)
        {
            if (
                GetImplementationRoot(control) is { } f
                && VisualStateManager.GetVisualStateGroups(f) is { } groups
            )
            {
                return groups.FirstOrDefault(g => g.Name == groupName);
            }

            return null;
        }
    }

    extension(FrameworkElement dob)
    {
        /// <summary>
        /// 获取元素相对于指定参考元素的边界矩形.
        /// </summary>
        public Rect GetBoundingRect(FrameworkElement relativeTo)
        {
            if (dob == relativeTo)
            {
                return new Rect(0, 0, relativeTo.ActualWidth, relativeTo.ActualHeight);
            }

            GeneralTransform transform = dob.TransformToVisual(relativeTo);
            Point pos = transform.TransformPoint(new Point());
            Point pos2 = transform.TransformPoint(new Point(dob.ActualWidth, dob.ActualHeight));

            return new Rect(pos, pos2);
        }
    }

    extension<T>(DependencyObject start)
        where T : FrameworkElement
    {
        /// <summary>
        /// 在视觉树中查找首个指定类型且名称匹配的后代元素.
        /// </summary>
        public T? GetFirstDescendantOfType(string name)
        {
            return FindFirstDescendantByName<T>(start, name);
        }
    }

    extension<T>(DependencyObject start)
        where T : DependencyObject
    {
        /// <summary>
        /// 在视觉树中查找首个指定类型（可选匹配条件）的后代元素.
        /// </summary>
        public T? GetFirstDescendantOfType(Func<T, bool>? predicate = null)
        {
            return FindFirstDescendant(start, predicate);
        }

        /// <summary>
        /// 在视觉树中向上查找首个指定类型的祖先元素.
        /// </summary>
        public T? GetFirstAncestorOfType()
        {
            DependencyObject? parent = VisualTreeHelper.GetParent(start);
            while (parent is not null)
            {
                if (parent is T matched)
                {
                    return matched;
                }

                parent = VisualTreeHelper.GetParent(parent);
            }

            return null;
        }
    }

    extension<T>(FrameworkElement start)
        where T : FrameworkElement
    {
        /// <summary>
        /// 广度优先遍历每一分支中首个匹配的指定类型后代元素.
        /// </summary>
        public IEnumerable<T> GetFirstLevelDescendantsOfType(Predicate<T>? predicate = null)
        {
            Queue<FrameworkElement> queue = new();
            int count = VisualTreeHelper.GetChildrenCount(start);

            for (int i = 0; i < count; i++)
            {
                if (VisualTreeHelper.GetChild(start, i) is FrameworkElement child)
                {
                    if (child is T c && (predicate is null || predicate(c)))
                    {
                        yield return c;
                    }
                    else
                    {
                        queue.Enqueue(child);
                    }
                }
            }

            while (queue.Count > 0)
            {
                FrameworkElement parent = queue.Dequeue();
                int count2 = VisualTreeHelper.GetChildrenCount(parent);

                for (int i = 0; i < count2; i++)
                {
                    if (VisualTreeHelper.GetChild(parent, i) is FrameworkElement child)
                    {
                        if (child is T c && (predicate is null || predicate(c)))
                        {
                            yield return c;
                        }
                        else
                        {
                            queue.Enqueue(child);
                        }
                    }
                }
            }
        }
    }

    extension(UIElement? element)
    {
        /// <summary>
        /// 判断元素本身或其后代当前是否持有键盘焦点.
        /// </summary>
        public bool ContainsFocus()
        {
            if (element is null)
            {
                return false;
            }

            if (FocusManager.GetFocusedElement() is not UIElement focused)
            {
                return false;
            }

            if (focused == element)
            {
                return true;
            }

            DependencyObject? parent = VisualTreeHelper.GetParent(focused);
            while (parent is not null)
            {
                if (parent == element)
                {
                    return true;
                }

                parent = VisualTreeHelper.GetParent(parent);
            }

            return false;
        }
    }

    private static T? FindFirstDescendant<T>(DependencyObject root, Func<T, bool>? predicate)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && (predicate is null || predicate(typed)))
            {
                return typed;
            }

            if (FindFirstDescendant(child, predicate) is { } result)
            {
                return result;
            }
        }

        return null;
    }

    private static T? FindFirstDescendantByName<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && typed.Name == name)
            {
                return typed;
            }

            if (FindFirstDescendantByName<T>(child, name) is { } result)
            {
                return result;
            }
        }

        return null;
    }
}
