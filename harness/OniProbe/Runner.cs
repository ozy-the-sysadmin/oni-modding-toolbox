using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// run?dll=&amp;type=&amp;method=&amp;arg=&amp;timeout= : loads a test assembly from bytes (so the same path can be rebuilt and
    /// re-run without restarting the game) and invokes a static method on the main thread.
    /// Supported shapes: static string M(string arg), static string M(), static IEnumerator M(string arg, StringBuilder output).
    /// The IEnumerator form is pumped by the harness across frames (exceptions are caught at every step, nested
    /// IEnumerators and Unity yield instructions are supported) and the reply is sent when it finishes or times out.
    /// </summary>
    internal static class Runner
    {
        private static bool resolverInstalled;

        public static void InstallResolver()
        {
            if (resolverInstalled)
            {
                return;
            }
            resolverInstalled = true;
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                string simple = new AssemblyName(args.Name).Name;
                Assembly found = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    // Last one wins: a test DLL loaded twice resolves to its newest copy.
                    if (string.Equals(a.GetName().Name, simple, StringComparison.OrdinalIgnoreCase))
                    {
                        found = a;
                    }
                }
                return found;
            };
        }

        public static IEnumerator Run(Req r, MonoBehaviour host)
        {
            StringBuilder output = new StringBuilder();
            object result = null;
            MethodInfo method = null;
            string error = null;
            try
            {
                method = Resolve(r);
                object[] args = BuildArgs(method, r.Get("arg", ""), output);
                result = method.Invoke(null, args);
            }
            catch (TargetInvocationException e)
            {
                error = "EXCEPTION " + e.InnerException;
            }
            catch (Exception e)
            {
                error = "ERR " + e.Message;
            }
            if (error != null)
            {
                r.Reply(Prefix(output) + error);
                yield break;
            }
            if (!(result is IEnumerator routine))
            {
                r.Reply(Prefix(output) + Reflect.Format(result));
                yield break;
            }
            float timeout = r.GetF("timeout", 120f);
            float deadline = Time.realtimeSinceStartup + timeout;
            Stack<IEnumerator> stack = new Stack<IEnumerator>();
            stack.Push(routine);
            int steps = 0;
            while (stack.Count > 0)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    string cleanup = Unwind(stack);
                    r.Reply(output + "\nTIMEOUT after " + timeout + " s (real time) in " + method.DeclaringType.Name + "." + method.Name + cleanup);
                    yield break;
                }
                IEnumerator top = stack.Peek();
                bool more;
                try
                {
                    more = top.MoveNext();
                    steps++;
                }
                catch (Exception e)
                {
                    stack.Pop();   // a throwing iterator has already run its own finally blocks
                    string cleanup = Unwind(stack);
                    r.Reply(output + "\nEXCEPTION " + e + cleanup);
                    yield break;
                }
                if (!more)
                {
                    stack.Pop();
                    continue;
                }
                object y = top.Current;
                if (y is IEnumerator nested)
                {
                    // Pumped here (not by Unity) so its exceptions are caught too. Also covers WaitUntil/WaitWhile.
                    stack.Push(nested);
                    if (nested is CustomYieldInstruction)
                    {
                        // CustomYieldInstruction.MoveNext returns keepWaiting; one check per frame.
                        stack.Pop();
                        while (((CustomYieldInstruction)nested).keepWaiting)
                        {
                            if (Time.realtimeSinceStartup > deadline)
                            {
                                break;
                            }
                            yield return null;
                        }
                    }
                    continue;
                }
                // null, WaitForEndOfFrame, WaitForSeconds(scaled game time), WaitForSecondsRealtime... handled by Unity.
                yield return y;
            }
            r.Reply(output.ToString());
        }

        private static string Prefix(StringBuilder output) => output.Length == 0 ? "" : output + "\n";

        /// <summary>
        /// Disposes the iterators still suspended (innermost first), which runs their finally blocks: a test that
        /// failed or timed out still puts back what it changed (library roots, options, open windows).
        /// </summary>
        private static string Unwind(Stack<IEnumerator> stack)
        {
            StringBuilder errors = new StringBuilder();
            while (stack.Count > 0)
            {
                try
                {
                    (stack.Pop() as IDisposable)?.Dispose();
                }
                catch (Exception e)
                {
                    errors.Append("\nCLEANUP EXCEPTION " + e);
                }
            }
            return errors.ToString();
        }

        private static MethodInfo Resolve(Req r)
        {
            string dll = r.Get("dll");
            string typeName = r.Get("type");
            string methodName = r.Get("method", "Run");
            if (string.IsNullOrEmpty(dll) || string.IsNullOrEmpty(typeName))
            {
                throw new Exception("run needs dll=<path> and type=<Type> (method= defaults to Run)");
            }
            if (!File.Exists(dll))
            {
                throw new Exception("dll not found: " + dll);
            }
            InstallResolver();
            Assembly asm = Assembly.Load(File.ReadAllBytes(dll));
            Type type = asm.GetType(typeName, false)
                ?? asm.GetTypes().FirstOrDefault(t => t.Name == typeName || t.FullName == typeName);
            if (type == null)
            {
                throw new Exception("type '" + typeName + "' not found in " + asm.GetName().Name + "; types: " +
                    string.Join(", ", asm.GetTypes().Where(t => !t.Name.StartsWith("<")).Select(t => t.FullName).ToArray()));
            }
            MethodInfo[] candidates = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == methodName).ToArray();
            if (candidates.Length == 0)
            {
                throw new Exception("no static method '" + methodName + "' on " + type.FullName);
            }
            return candidates.OrderByDescending(m => m.GetParameters().Length).First();
        }

        private static object[] BuildArgs(MethodInfo m, string arg, StringBuilder output)
        {
            ParameterInfo[] ps = m.GetParameters();
            object[] args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                Type t = ps[i].ParameterType;
                if (t == typeof(string))
                {
                    args[i] = arg;
                }
                else if (t == typeof(StringBuilder))
                {
                    args[i] = output;
                }
                else
                {
                    throw new Exception("unsupported parameter " + ps[i].Name + " : " + t.Name + " (use string and StringBuilder)");
                }
            }
            return args;
        }
    }
}
