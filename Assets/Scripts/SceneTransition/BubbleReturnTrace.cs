#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.IO;
using System.Text;
using Cysharp.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 明示的な比較テストと開発ビルド専用。記録中の文字列生成とファイル出力を避ける。
/// </summary>
internal sealed class BubbleReturnTrace
{
    private struct Sample
    {
        internal int Frame;
        internal double Time;
        internal long Bytes;
    }

    private static BubbleReturnTrace _current;
    private static int _sequence;
    private static bool _enabled;
    private readonly Sample[] _samples = new Sample[8192];
    private readonly char _mode;
    private bool _profileOnly;
    private int _count;
    private double _start;
    private double _request = -1;
    private double _loaded = -1;
    private double _requested = -1;
    private int _requestFrame, _loadedFrame;
    internal static bool ProfileValid { get; private set; }

    // 同一フレーム内の完了も許容する。欠測や時刻の逆転は診断成功にしない。
    private static bool Ordered(double start, double returned, double completed) =>
        start >= 0 && start <= returned && returned <= completed && double.IsFinite(completed);
    private double _covered = -1;
    private double _present = -1;
    private double _drained = -1;
    private double _invoke;
    private bool _finished;
    private Exception _error;
    private static double Now => Time.realtimeSinceStartupAsDouble;
    private double Ms => (Now - _start) * 1000d;

    internal static bool Busy => _current != null;
    internal static bool Passed { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        _current = null;
        _standby = null;
        _sequence = 0;
        ProfileValid = false;
        _enabled = !Application.isEditor &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-bubbleTrace") >= 0;
    }

    private BubbleReturnTrace(char mode) => _mode = mode;

    // 実プレイでは押下時に記録用配列を確保しない。
    private static BubbleReturnTrace _standby;

    internal static void Prepare()
    {
        if (_enabled && _standby == null)
            _standby = new BubbleReturnTrace('D');
    }

    internal static void StartPlayer()
    {
        if (!_enabled || Busy || _standby == null) return;
        var trace = _standby;
        _standby = null;
        trace.Record(null).Forget();
    }

    internal static void StartTest(char mode, ResultManager result)
    {
        if (Busy || mode < 'A' || mode > 'D' || result.PreparedReturn == null)
            throw new InvalidOperationException("比較テストの開始条件を満たしていません。");
        new BubbleReturnTrace(mode).Record(result).Forget();
    }

    internal static void StartProfile(char mode, ResultManager result)
    {
        if (Busy || (mode != 'C' && mode != 'D') || !result || !result.PreparedReturn)
            throw new InvalidOperationException("Profiler記録の開始条件を満たしていません。");
        new BubbleReturnTrace(mode) { _profileOnly = true }.Record(result).Forget();
    }

    internal static void Request()
    {
        if (!Busy) return;
        _current._requestFrame = Time.frameCount;
        _current._request = _current.Ms;
    }

    internal static void Observe(AsyncOperation operation)
    {
        if (!Busy || operation == null) return;
        _current._requested = _current.Ms;
        operation.completed += _current.Loaded;
    }

    private void Loaded(AsyncOperation operation)
    {
        _loaded = Ms;
        _loadedFrame = Time.frameCount;
    }

    internal static void Covered()
    {
        if (Busy) _current._covered = _current.Ms;
    }

    internal static void Present()
    {
        if (Busy) _current._present = _current.Ms;
    }

    internal static void Drained()
    {
        if (Busy) _current._drained = _current.Ms;
    }

    internal static void Returned()
    {
        if (Busy) _current._invoke = _current.Ms;
    }

    private async UniTask Record(ResultManager result)
    {
        _current = this;
        Passed = false;
        ProfileValid = false;
        var priority = Application.backgroundLoadingPriority;
        ProfilerRecorder gc = default;
        AsyncOperation load = null;
        try
        {
            try
            {
                gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            }
            catch (Exception)
            {
                // 未対応環境では欠測値を保存し、復帰操作を妨げない。
            }
            int first = Time.frameCount;
            _start = Now;
            if (_mode == 'B')
                Animate(result.PreparedReturn).Forget();
            else if (_mode == 'C')
            {
                Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
                load = TitleScenePreloader.Begin();
                if (load == null) throw new InvalidOperationException("読み込み要求失敗");
            }
            else if (_mode == 'D' && result != null)
                result.BackToTitle();

            if (result != null) _invoke = Ms;
            do
            {
                await UniTask.NextFrame(PlayerLoopTiming.LastUpdate);
                double elapsed = Ms;
                if (_count == _samples.Length || elapsed > 20000)
                    throw new TimeoutException("記録上限に到達しました。");
                _samples[_count++] = new Sample
                {
                    Time = elapsed, Frame = Time.frameCount,
                    Bytes = gc.Valid && gc.Count > 0 ? gc.LastValue : -1
                };
                if (_error != null) throw _error;
                if (_mode == 'A') _finished = elapsed >= 900;
                if (_mode == 'C') _finished = elapsed >= 900 && load.isDone && _loaded >= 0 &&
                    TitleScenePreloader.Prepared != null && TitleScenePreloader.Prepared.didStart &&
                    !TitleScenePreloader.Prepared.IsMusicLoading;
                if (_mode == 'D') _finished = !BubbleSceneTransition.IsRunning;
            } while (!_finished);

            // 最終サンプル直後の描画に書き出し負荷を載せない。
            await UniTask.DelayFrame(3);
            await SaveAsync(first);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }
        finally
        {
            try
            {
                if (gc.Valid) gc.Dispose();
                if (_mode == 'C')
                {
                    try
                    {
                        while (load != null && !load.isDone) await UniTask.NextFrame();
                    }
                    finally
                    {
                        TitleScenePreloader.Finish();
                        Application.backgroundLoadingPriority = priority;
                    }
                    Scene title = SceneManager.GetSceneByName("TitleScene");
                    if (title.isLoaded) await SceneManager.UnloadSceneAsync(title);
                }
            }
            finally
            {
                if (_current == this) _current = null;
            }
        }
    }

    private async UniTask Animate(BubbleSceneTransition overlay)
    {
        try
        {
            await overlay.TraceEffectAsync();
            _finished = true;
        }
        catch (Exception error)
        {
            _error = error;
        }
    }

    private string Phase(double time)
    {
        if (_drained >= 0 && time >= _drained) return "after";
        if (_present >= 0 && time >= _present) return "reveal";
        if (_covered >= 0 && time >= _covered) return "hold";
        if (_mode == 'C') return _loaded >= 0 && time >= _loaded ? "loaded" : "loading";
        return _mode == 'A' ? "baseline" : "cover";
    }

    private async UniTask SaveAsync(int first)
    {
        var csv = new StringBuilder("from,to,elapsedMs,intervalMs,phase,gcLastBytes,over25\n");
        int from = first;
        double previous = 0;
        var phaseMax = new System.Collections.Generic.Dictionary<string, double>();
        var intervals = new double[_count];
        int worst = 0;
        int over = 0;
        int severe = 0;
        for (int i = 0; i < _count; i++)
        {
            Sample s = _samples[i];
            double dt = intervals[i] = s.Time - previous;
            if (dt > intervals[worst]) worst = i;
            if (dt > 25) over++;
            if (dt >= 50) severe++;
            string phase = i == 0 ? "start" : Phase(previous);
            phaseMax.TryGetValue(phase, out double peak);
            phaseMax[phase] = Math.Max(peak, dt);
            csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2:R},{3:R},{4},{5},{6}\n",
                from, s.Frame, s.Time, dt, phase, s.Bytes, dt > 25 ? 1 : 0);
            previous = s.Time;
            from = s.Frame;
        }
        Array.Sort(intervals);
        double max = intervals[_count - 1];
        double p99 = intervals[(int)Math.Ceiling(_count * 0.99) - 1];
        bool valid = _mode == 'A' || (_mode == 'B' && _request < 0 && _drained >= 0) ||
            (_mode == 'C' && _loaded >= 0 && _covered < 0) ||
            (_mode == 'D' && _loaded >= 0 && _drained >= 0 &&
             SceneManager.GetActiveScene().name == "TitleScene");
        string name = $"Bubble_{_mode}_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{++_sequence}";
        if (_profileOnly) name = "Profile_" + name;
        string path = Path.Combine(Application.persistentDataPath, name);
        string report = FormattableString.Invariant($"BubbleTrace mode={_mode} editor={Application.isEditor} run={_sequence} valid={valid} count={_count} firstMs={_samples[0].Time:F3} invokeMs={_invoke:F3} requestMs={_request:F3} loadedMs={_loaded:F3} coveredMs={_covered:F3} presentMs={_present:F3} drainedMs={_drained:F3} over25={over} atLeast50={severe} max={max:F3} p99={p99:F3}");
        // 最大区間の両端をCSVと対応付ける。LastValueはGC停止時間ではない。
        int fromFrame = worst == 0 ? first : _samples[worst - 1].Frame;
        bool ordered = Ordered(_request, _requested, _loaded);
        double call = ordered ? _requested - _request : -1;
        double wait = ordered ? _loaded - _requested : -1;
        bool profile = valid && ordered && first <= _requestFrame && _requestFrame <= _loadedFrame
            && _loadedFrame <= _samples[_count - 1].Frame;
        report += FormattableString.Invariant($" profileValid={profile} firstFrame={first} requestFrame={_requestFrame} loadedFrame={_loadedFrame} callMs={call:F4} waitMs={wait:F4} worst={fromFrame}..{_samples[worst].Frame} firstGcBytes={_samples[0].Bytes} worstGcBytes={_samples[worst].Bytes}");
        foreach (var pair in phaseMax)
            report += FormattableString.Invariant($" {pair.Key}MaxMs={pair.Value:F3}");
        // ディスク待ちを次のタイトル操作に持ち込まない。
        string data = csv.ToString();
#if UNITY_WEBGL && !UNITY_EDITOR
        Debug.Log(report);
        Passed = valid && max <= 1000d / 30d && p99 <= 25d;
#else
        await UniTask.RunOnThreadPool(() =>
        {
            File.WriteAllText(path + ".csv", data);
            File.WriteAllText(path + ".txt", report);
        });
        Debug.Log(report + " path=" + path);
        Passed = valid && max <= 1000d / 30d && p99 <= 25d;
#endif
        ProfileValid = profile;
    }
}
#endif
