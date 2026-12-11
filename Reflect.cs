using System;
using System.Linq;
using System.Reflection;

namespace Terraria.HighFPS
{
    static class Reflect
    {
        private static MethodInfo FindMethod(Type type, string methodName, BindingFlags flags)
        {
            while (type != null)
            {
                var m = type.GetMethod(methodName, flags | BindingFlags.DeclaredOnly);
                if (m != null)
                    return m;
                type = type.BaseType;
            }
            return null;
        }

        private static FieldInfo FindField(Type type, string fieldName, BindingFlags flags)
        {
            while (type != null)
            {
                var f = type.GetField(fieldName, flags | BindingFlags.DeclaredOnly);
                if (f != null)
                    return f;
                type = type.BaseType;
            }
            return null;
        }

        private static PropertyInfo FindProperty(Type type, string propertyName, BindingFlags flags)
        {
            while (type != null)
            {
                var p = type.GetProperty(propertyName, flags | BindingFlags.DeclaredOnly);
                if (p != null)
                    return p;
                type = type.BaseType;
            }
            return null;
        }

        public static T Invoke<T>(object target, string methodName, params object[] param)
        {
            if (target == null) return default;
            var m = FindMethod(target.GetType(), methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            return m == null ? default : (T)m.Invoke(target, param);
        }

        public static object Invoke(Type target, string methodName, params object[] param)
        {
            var m = FindMethod(target, methodName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
            return m?.Invoke(null, param);
        }

        public static object InvokeS(Assembly assembly, string typename, string methodName, params object[] param)
        {
            var type = assembly.GetType(typename);
            var method = type?.GetMethod(methodName, param.Select((x) => x.GetType()).ToArray());
            return method?.Invoke(null, param);
        }

        public static T Invoke<T>(object target, string methodName, BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance, params object[] param)
        {
            if (target == null) return default;
            var m = FindMethod(target.GetType(), methodName, flags);
            return m == null ? default : (T)m.Invoke(target, param);
        }

        public static object Invoke(Type target, string methodName, BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance, params object[] param)
        {
            var method = FindMethod(target, methodName, flags);
            return method?.Invoke(null, new object[] { param });
        }

        public static T GetF<T>(object target, string fieldName)
        {
            if (target == null) return default;
            var f = FindField(target.GetType(), fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            return f == null ? default : (T)f.GetValue(target);
        }

        public static void SetF<T>(object target, string fieldName, T value)
        {
            if (target == null) return;
            var f = FindField(target.GetType(), fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            f?.SetValue(target, value);
        }

        public static T GetP<T>(object target, string propertyName)
        {
            if (target == null) return default;
            var p = FindProperty(target.GetType(), propertyName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            return p == null ? default : (T)p.GetValue(target);
        }

        public static void SetP<T>(object target, string propertyName, T value)
        {
            if (target == null) return;
            var p = FindProperty(target.GetType(), propertyName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            p?.SetValue(target, value);
        }
    }
}
