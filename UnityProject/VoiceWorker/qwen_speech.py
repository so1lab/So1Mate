"""So1Mate local speech. JSON lines on stdin, indexed signed PCM16 chunks on stdout."""
import sys, os, threading, json, queue, base64, pathlib, traceback, re, copy, time

wire = sys.stdout
sys.stdout = sys.stderr
root = pathlib.Path(sys.argv[1]).resolve()
os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  TOKENIZERS_PARALLELISM="false", GRADIO_ANALYTICS_ENABLED="False")
requests = queue.Queue(maxsize=1)
latest = 0
late_focus = None
active_pause = None

wire_lock = threading.Lock()

def send(event, seq=0, pcm="", **metrics):
    with wire_lock:
        print(json.dumps(dict(kind=event, seq=seq, pcm=pcm, **metrics),separators=(',',':')), file=wire, flush=True)

def watch_startup():
    # Windows venv launchers can leave the real interpreter running if the
    # player closes or kills the launcher before torch finishes importing.
    # Wait on process handles, never on stdin, during this phase.
    if os.name != "nt" or len(sys.argv) < 5 or not sys.argv[4].isdigit():
        return
    import ctypes
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.restype = ctypes.c_void_p
    def wait(handle):
        try:
            if kernel.WaitForSingleObject(handle, -1) == 0:
                os._exit(0)
        finally:
            kernel.CloseHandle(handle)
    for pid in {int(sys.argv[4]), os.getppid()}:
        handle = kernel.OpenProcess(0x100000, False, pid)  # SYNCHRONIZE
        if handle:
            threading.Thread(target=wait, args=(ctypes.c_void_p(handle),), daemon=True).start()
        elif ctypes.get_last_error() == 87:  # process already gone
            os._exit(0)

def put_latest(jobs, item):
    # Each queue has one producer. A consumer may win the race to pop.
    try:
        jobs.put_nowait(item)
    except queue.Full:
        try:
            jobs.get_nowait()
        except queue.Empty:
            pass
        jobs.put_nowait(item)

def receive():
    global latest, late_focus
    try:
        for line in sys.stdin:
            msg = json.loads(line.lstrip("\ufeff"))
            seq = int(msg["seq"])
            if msg.get("locate"):
                # The host sends this after dequeue acknowledgement or PCM. A stale control
                # must never supersede a newer synthesis or cancellation.
                if seq != latest:
                    continue
                late_focus = (seq, msg.get("focus") or "")
                probe = active_pause
                if probe is not None and probe.seq == seq:
                    probe.attach(late_focus[1])
                del probe
            else:
                latest = seq
                late_focus = None
            put_latest(requests, msg)
    finally:
        # Never orphan the GPU process if the desktop player terminates.
        os._exit(0)

# Only host-defined cues enter the instruction channel. Dialogue stays in text.
STYLES = {
    "mischievous": "俏皮地说，像在跟熟人开小玩笑，带点忍不住的笑意，尾音轻轻上扬。",
    "happy": "开心明亮，笑着分享一个好消息，轻快自然。",
    "pout": "微微噘嘴，有一点不服气和撒娇，语尾略微拖长，别喊。",
    "shy": "有点害羞，声音轻一点，含着笑，略带迟疑。",
    "gentle": "像在身边轻声安慰朋友，柔和、温暖，留一点停顿。",
    "thinking": "像在边想边说，开头稍微犹豫，声音自然放轻。",
    "surprised": "有点意外，起音明亮上扬，随后自然回落。",
    "relieved": "如释重负地轻松说话，带一点温暖的笑意。",
    "dry": "故意一本正经地吐槽，平静克制，句尾轻轻落下。",
}
PACE = {"quick": "语速稍快，干脆利落。", "gentle": "语速稍慢，留一点气口。"}

def phrases(text, anchor):
    # Anchor offsets use Unicode code points. Keep short interjections and their answer together.
    groups = [(text, False)]
    if 0 < anchor < len(text) and all(any(c.isalnum() for c in part) for part in (text[:anchor], text[anchor:])):
        groups = [(text[:anchor], False), (text[anchor:], True)]
    for line, marked in groups:
        start = 0
        for m in re.finditer(r'[。！？!?；\n…]+[”’」』）]*|[，,、]', line):
            end = m.end()
            if end-start < (32 if m[0][0] in "，,、" else 10) or len(line)-end < 6:
                continue
            if not any(c.isalnum() for c in line[end:]) or not any(c.isalnum() for c in line[start:end]):
                continue
            yield line[start:end], marked
            start, marked = end, False
        yield line[start:], marked

class ChineseTiming:
    def __init__(self, folder):
        import onnxruntime as ort
        import numpy as np
        opts = ort.SessionOptions()
        opts.intra_op_num_threads = 3
        opts.inter_op_num_threads = 1
        self.session = ort.InferenceSession(str(folder/'model.int8.onnx'), opts, providers=['CPUExecutionProvider'])
        meta = self.session.get_modelmeta().custom_metadata_map
        assert meta['model_type']=='sense_voice_ctc'
        self.mean,self.scale = (np.fromstring(meta[key],sep=',',dtype=np.float32) for key in ('neg_mean','inv_stddev'))
        self.tokens = {int(row.rsplit(' ',1)[1]):row.rsplit(' ',1)[0] for row in (folder/'tokens.txt').read_text(encoding='utf8').split('\n') if ' ' in row}
    def emissions(self, audio):
        import torch, torchaudio, numpy as np
        # PCM16, 24 kHz -> 16 kHz Kaldi fbank, stack 7 frames at a stride of 6.
        wav = torch.tensor(np.frombuffer(audio,dtype='<i2').astype('float32')).view(1,-1)
        fb = torchaudio.compliance.kaldi.fbank(torchaudio.functional.resample(wav,24000,16000),
                num_mel_bins=80, dither=0, sample_frequency=16000, window_type='hamming').numpy()
        ix = np.arange(0,len(fb),6)[:,None]+np.arange(-3,4)
        x = fb[ix.clip(0,len(fb)-1)].reshape(1,-1,560)
        val = lambda n:np.array([n],np.int32)
        out = self.session.run(None,dict(x=(x+self.mean)*self.scale,x_length=val(x.shape[1]),language=val(3),text_norm=val(15)))[0][0]
        return out[4:]

    def transcribe(self, audio):
        return [(self.tokens.get(int(k),''),i*.06) for i,k in enumerate(self.emissions(audio).argmax(-1)) if k]

    @staticmethod
    def phrase_start(labels, expected, index, key):
        # Align the generated prefix, including omissions, rather than
        # requiring an ASR-perfect first word. Reject unsupported guesses.
        from difflib import SequenceMatcher
        actual = ''.join(c for c,_ in labels)
        if not actual or actual.count(key)>1:
            return None
        matching = SequenceMatcher(None,expected,actual,autojunk=False)
        points={a+i:b+i for a,b,n in matching.get_matching_blocks() for i in range(n)}
        j=points.get(index)
        # A single ASR substitution can be bridged only between two anchors
        # on each side, with the same token count and plausible local cadence.
        if j is None and index>=2 and index-1 in points:
            mid=points[index-1]+1
            if all(points.get(index+d)==mid+d for d in (-2,-1,1,2)) and mid+1<len(labels):
                if .06<=labels[mid][1]-labels[mid-1][1]<=.48 and .06<=labels[mid+1][1]-labels[mid][1]<=.48:
                    j=mid
        if j is None or abs(j-index)>2:
            return None
        support=sum(points.get(index+d)==j+d for d in range(-2,4))
        if support<3 and not (len(key)==2 and actual[j:j+2]==key and abs(j-index)<=1):
            return None
        if points.get(index+1)!=j+1 and not (points.get(index)==j and points.get(index+2)==j+2 and support>=4):
            return None
        return round(labels[j][1]*24000)

    @staticmethod
    def refine(audio, stamp, after_separator=False):
        # A CTC token is a 60 ms bin, not the onset of a syllable.
        # Only adjust close to a clear silence -> speech transition.
        import numpy as np
        pcm=np.frombuffer(audio,dtype='<i2')
        n=len(pcm)//240
        if n<8:
            return stamp
        energy=np.sqrt(np.mean(pcm[:n*240].astype(np.float32).reshape(-1,240)**2,axis=1))
        noise=max(50.,float(np.quantile(energy,.88))*.045)
        k=stamp//240
        candidates=[i for i in range(max(5,k-11),min(n-3,k+7))
                    if max(energy[i-5:i])<noise and energy[i]>=noise and
                       max(energy[i:i+4])>=noise*2.5]
        if not candidates:
            return stamp
        edge = min(candidates,key=lambda i:abs(i-k))*240
        # A nearby gap can be the start of the PRECEDING syllable. A
        # punctuation boundary directly before the quoted word is stronger
        # evidence than a generic energy dip in the middle of speech.
        if not after_separator and abs(edge-stamp)>1200:
            return stamp
        return edge

    def locate(self, audio, text, quote):
        clean = lambda s: ''.join(c for c in s if c.isalnum())
        if not quote or text.count(quote)!=1:
            return None
        expected, key = clean(text), clean(quote)
        index = len(clean(text[:text.index(quote)]))
        if not index or len(key)<2 or expected.count(key)!=1:
            return None
        # Anchor the CTC bins to the same first phonation as the Unity clock.
        # A variable amount of digital padding would otherwise move all bins.
        import numpy as np
        pcm = np.frombuffer(audio, dtype='<i2')
        voiced = np.flatnonzero((pcm>393)|(pcm< -393))
        if not voiced.size:
            return None
        onset = int(voiced[0])
        labels = [(c,stamp) for token,stamp in self.transcribe(audio[onset*2:]) for c in clean(token)]
        stamp=self.phrase_start(labels,expected,index,key)
        if stamp is None:
            return None
        prefix=text[:text.index(quote)].rstrip()
        return self.refine(audio,onset+stamp, bool(prefix and prefix[-1] in '，。；！？!?…—：:,、'))

def local_timing(root):
    # Optional existing local model, no microphone or download.
    name = "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17"
    paths = [root/"Timing",root.parent/name]
    if root.parent.name=="Work":
        paths.append(root.parent.parent/"Cache"/"Voice"/name)
    try:
        for folder in paths:
            if (folder/"model.int8.onnx").is_file() and (folder/"tokens.txt").is_file():
                engine=ChineseTiming(folder)
                engine.transcribe(bytes(30720))
                return engine
    except Exception:
        pass
    return None

class FocusWorker:
    """Only immutable PCM snapshots cross threads. No GPU work on this thread."""
    def __init__(self, engine):
        self.engine = engine
        self.jobs = queue.Queue(maxsize=3)
        threading.Thread(target=self.consume,daemon=True,name="spoken-focus").start()

    def submit(self, seq, base, samples, part, quote):
        item=(seq, base, bytes(samples), part, quote)
        put_latest(self.jobs, item)

    def consume(self):
        resolved = None
        while True:
            seq,base,audio,text,quote = self.jobs.get()
            if seq!=latest or seq==resolved:
                continue
            try:
                stamp=self.engine.locate(audio,text,quote)
            except Exception:
                continue
            if stamp is not None and seq==latest:
                resolved=seq
                send("focus",seq,str(base+stamp))


class PauseProbe:
    """Early lower bound for a cue in the clause after a short spoken prefix.

    A long pause can still be open at the end of the very first chunk. Waiting
    for two recognized syllables after that pause is too late for anticipation.
    """
    @classmethod
    def create(cls, seq, text, quote, prepared):
        separator = re.search(r'[。！？!?；，,、…—：:]+[”’」』）“‘「『（\s]*', text)
        if not separator or separator.end() == len(text):
            return None
        units = sum(c.isalnum() for c in text[:separator.start()])
        if not 1 <= units <= 4:
            return None
        probe = cls(seq, text, separator.end(), units)
        if not prepared:
            probe.attach(quote)
            if not probe.matched:
                return None
        return probe

    def __init__(self, seq, text, start, units):
        self.seq, self.text, self.start, self.units = seq, text, start, units
        self.audio = bytearray()
        self.floor = self.sent = 0
        self.matched = self.attached = False
        self.lock = threading.Lock()

    def attach(self, quote):
        # A prepared line may already be complete. Publish the precomputed
        # bound on adoption, without waiting for another chunk or ASR.
        with self.lock:
            if self.attached:
                return
            pos = self.text.find(quote, self.start) if quote else -1
            # The first pause also bounds a nearby word a few syllables
            # into the next clause. Never cross another punctuation break.
            self.matched = (pos >= self.start and 2 <= len(quote) <= 18
                            and self.text.count(quote) == 1 and pos-self.start <= 6
                            and all(c.isalnum() for c in self.text[self.start:pos]))
            self.attached = True
            self.publish()

    def publish(self):
        if self.matched and self.floor > self.sent and self.seq == latest:
            self.sent = self.floor
            send("focus_floor", self.seq, str(self.floor))

    def update(self, data):
        if self.audio is None or self.seq != latest or (self.attached and not self.matched):
            return
        import numpy as np
        # Only the opening breath is relevant. Bound storage and work even
        # for malformed, very quiet or unusually long streams.
        self.audio.extend(data[:3*24000*2-len(self.audio)])
        n = len(self.audio)//480  # 10 ms, 24 kHz PCM16
        if n < 20:
            return
        pcm = np.frombuffer(self.audio, dtype='<i2', count=n*240).astype(np.float32)
        if n == 300:
            self.audio = None
        rms = np.sqrt(np.mean(pcm.reshape(n,240)**2, axis=1))
        gate = max(50., float(rms.max())*.018)
        voiced = np.flatnonzero(rms >= gate*2.5)
        if len(voiced) < 7:
            return
        first = int(voiced[0])
        quiet = rms < gate
        quiet[1:-1] |= quiet[:-2] & quiet[2:]  # Ignore an isolated 10 ms click.
        changes = np.flatnonzero(np.diff(np.r_[False, quiet, False]))
        for start, end in changes.reshape(-1,2):
            # Ignore leading padding, closure consonants and gaps too far
            # from the prefix to belong to this punctuation mark.
            if end-start < 11 or start-first < self.units*9:
                continue
            # A drawn-out first syllable can span the whole first packet.
            # Allow one sustained vowel, but ignore pauses implausibly late
            # for the short prefix that precedes the cue.
            if start-first > self.units*32+54:
                self.audio = None
                return
            if end < n and np.count_nonzero(rms[end:end+7] >= gate*2) >= 2:
                self.audio = None
            with self.lock:
                self.floor = max(self.floor, int(end)*240-1)
                self.publish()
            return


class DraftFocus:
    """Bounded PCM for the optional cue chosen after draft synthesis began."""
    def __init__(self, seq, text, locator, frames=8):
        self.seq, self.text, self.locator = seq, text, locator
        self.stride = frames*1920
        self.audio = bytearray()
        self.submitted = 0
        self.attempts = 0

    def update(self, data=None):
        if self.audio is None or self.seq != latest:
            return
        if data is not None:
            if len(self.audio)+len(data) > 46*24000*2:
                self.audio = None
                return
            self.audio.extend(data)
        request = late_focus
        if request is None or request[0] != self.seq:
            return
        quote = request[1]
        if not (2 <= len(quote) <= 18 and self.text.count(quote) == 1):
            self.audio = None
            return
        # Include inter-phrase silence in this full-line timeline. Early probes
        # may resolve the cue before the end of an adopted stream.
        if data is not None:
            prefix = self.text[:self.text.index(quote)]
            # A provisional probe can use a partial sentence. locate() still
            # requires neighbouring recognized tokens before committing.
            threshold = int((sum(c.isalnum() for c in prefix)*.17+.39)*24000)
            if self.attempts >= 3 or len(self.audio)//2 < threshold+self.attempts*self.stride:
                return
        if self.submitted < len(self.audio):
            self.locator.submit(self.seq, 0, self.audio, self.text, quote)
            self.attempts += 1
            self.submitted = len(self.audio)


# The reference text is part of the ICL prompt. Match it to the recorded
# words per speaker, both for warm-up and for actual replies.
_BASE_LINE = "诶？你怎么又在看她呀？我也很可爱嘛！"
REFERENCE_TEXT = dict.fromkeys(("Spark", "Mochi", "Soda", "So1Fish"), _BASE_LINE)


def voice_stream(model, refs, designed, speaker, **args):
    if designed:
        return model.generate_voice_clone_streaming(
            ref_audio=str(refs / (speaker + ".wav")), xvec_only=False,
            ref_text=REFERENCE_TEXT[speaker], **args)
    return model.generate_custom_voice_streaming(speaker=speaker, **args)


class Superseded(Exception):
    """A new seq owns the worker. Neither an inference error nor an EOS."""


class FrameGate:
    # faster-qwen3-tts emits PCM only every 5–8 codes. Check between graph
    # replays so a corrected draft can take over after just one code. Never
    # interrupt a replay or run two generations against the shared KV cache.
    def __init__(self, graph, seq):
        self.graph, self.seq = graph, seq
        self.first_step = None

    def __getattr__(self, name):
        return getattr(self.graph, name)

    def run(self, *args, **kwargs):
        if self.seq != latest:
            raise Superseded()
        if self.first_step is None:
            self.first_step = time.perf_counter()
        return self.graph.run(*args, **kwargs)


def gated_model(model, seq):
    graph = getattr(model, "predictor_graph", None)
    # If startup priming was skipped, let the resident wrapper capture its
    # graphs and set its warm flag. Cold/other backends cancel at PCM boundaries.
    if not getattr(model, "_warmed_up", False) or not callable(getattr(graph, "run", None)):
        return model, None
    # Request-local shallow view of the Python wrapper only. No copy of
    # weights, prompt cache or graphs and no mutation of the resident model.
    view = copy.copy(model)
    gate = FrameGate(graph, seq)
    view.predictor_graph = gate
    return view, gate


def current_stream(seq, stream):
    # Release the suspended generator and GPU tensors on cancellation, even
    # if no subsequent utterance arrives to replace the stream.
    try:
        iterator = iter(stream)
        while seq == latest:
            item = next(iterator, None)
            if item is None or seq != latest:
                break
            yield item
    except Superseded:
        if seq == latest:
            raise
    finally:
        close = getattr(stream, "close", None)
        if close is not None:
            close()


def run():
    global active_pause
    watch_startup()
    import torch
    import numpy as np
    from faster_qwen3_tts import FasterQwen3TTS
    if not torch.cuda.is_available():
        send("no_cuda")
        return
    designed = len(sys.argv) > 2 and sys.argv[2] == "designed"
    refs = pathlib.Path(__file__).resolve().parent / "Voices"
    allowed = tuple(REFERENCE_TEXT) if designed else ("Vivian", "Serena")
    send("loading")
    model = FasterQwen3TTS.from_pretrained(str(root/("Base" if designed else "model")),device="cuda",dtype=torch.bfloat16,
                                         attn_implementation="sdpa",max_seq_len=1024)
    # Torch initialization may lock stdin on Windows. Start the reader only after import.
    threading.Thread(target=receive,daemon=True).start()
    send("alignment")
    # The timing model uses the CPU only. Overlap its load with CUDA priming,
    # but don't allow the first real segment to race the alignment worker.
    timings = []
    alignment = threading.Thread(target=lambda: timings.append(local_timing(root)),
                                 daemon=True, name="prepare-local-timing")
    alignment.start()
    # Prime exactly the selected voice, including its prompt cache and CUDA
    # graphs. Never send warmup audio or touch the user's sequence numbers.
    warm = len(sys.argv)>3 and sys.argv[3] in allowed
    if warm and not latest:
        send("priming")
        # Only full, consecutive PCM packets predict sustained service.
        # Measure the actual codec (including GPU-to-CPU transfer), not
        # graph capture, prompt setup, or a truncated tail.
        probe, previous = [], None
        with torch.inference_mode():
            got_pcm=False
            stream=voice_stream(model, refs, designed, sys.argv[3],
                    text="你好，听得到吗？", language="Chinese", chunk_size=6, max_new_tokens=18,
                    instruct=None, temperature=.75)
            for pcm, rate, _ in current_stream(0, stream):
                got_pcm |= rate==24000 and np.size(pcm)>0
                if rate==24000 and np.size(pcm)==6*1920:
                    stamp=time.perf_counter()
                    if previous is not None:
                        probe.append(round((stamp-previous)*1000))
                    previous=stamp
            if not latest and not got_pcm:
                raise RuntimeError("empty priming stream")
        if not latest:
            send("primed",probeMs=max(probe,default=0))
    alignment.join()
    timing = timings[0] if timings else None
    locator = FocusWorker(timing) if timing is not None else None
    if locator is not None:
        send("timing")
    send("ready")
    draft = None
    while True:
        try:
            msg = requests.get(timeout=10)
        except queue.Empty:
            try:
                free, _ = torch.cuda.mem_get_info()
                if free < 1536*1024**2:
                    send("pressure")
            except Exception:
                pass
            continue
        seq = int(msg["seq"])
        text = msg.get("text","")
        if seq != latest:
            continue
        if msg.get("locate"):
            if draft is not None and draft.seq == seq:
                draft.update()
                draft = None
            continue
        draft = None
        active_pause = None
        if not text:
            continue
        try:
            if len(text)>160 or msg["speaker"] not in allowed:
                raise ValueError("invalid request")
            begin = time.perf_counter()
            session, gate = gated_model(model, seq)
            frames = msg.get("packetFrames")
            if type(frames) is not int or frames not in (5,6,7,8):
                frames = 8
            if msg.get("prepare") and locator is not None:
                draft = DraftFocus(seq, text, locator, frames)
            with torch.inference_mode():
                style, pace = msg.get("style"), msg.get("pace")
                quote = msg.get("focus") or ""
                active_pause = PauseProbe.create(seq, text, quote, msg.get("prepare"))
                if msg.get("prepare") and msg.get("ackDraft") and seq == latest:
                    send("draft_ready",seq)
                parts = list(phrases(text, int(msg.get("anchor", 0))))
                if quote and text.count(quote)==1 and not any(quote in p for p,_ in parts) and not msg.get("anchor"):
                    parts=[(text,False)]
                aligning = timing is not None and len(quote)>=2 and text.count(quote)==1
                samples = 0
                before = any(mark for _, mark in parts)
                for index, (part, mark) in enumerate(parts):
                    if seq != latest:
                        break
                    if mark:
                        before = False
                    mood = None if before else style
                    instruction = STYLES.get(mood, "") + PACE.get(pace, "")
                    args = dict(text=part.strip(), language="Chinese", chunk_size=frames, instruct=instruction or None,
                                max_new_tokens=min(510, 36+len(part)*6), temperature=0.75)
                    stream = voice_stream(session,refs,designed,msg["speaker"],**args)
                    started = False
                    focus = aligning and quote in part
                    if focus:
                        prefix = part[:part.index(quote)]
                        offset = sum(c.isalnum() for c in prefix)
                        if offset==0 and index==0:
                            focus=False  # The host has a sample-accurate first phonation marker.
                        block=bytearray()
                        # Sample after the first few syllables of the target,
                        # accounting for a question, exclamation or long breath.
                        breath = .46 if re.search(r'[。！？?!…—]',prefix) else .19 if re.search(r'[，,；]',prefix) else 0
                        threshold=int((offset*.17+.39+breath)*24000)
                        attempts=0
                        submitted=0
                    for wav, rate, _ in current_stream(seq, stream):
                        if rate != 24000:
                            raise ValueError("sample rate")
                        wave = np.nan_to_num(np.asarray(wav).reshape(-1))
                        if not wave.size:
                            continue
                        if not started:
                            if index:
                                gap = {"quick": 55, "gentle": 160}.get(pace, 95)
                                silence = bytes(gap*48)
                                send("chunk", seq, base64.b64encode(silence).decode("ascii"))
                                if active_pause is not None:
                                    active_pause.update(silence)
                                if draft is not None:
                                    draft.update(silence)
                                samples+=gap*24
                            if mark:
                                send("anchor", seq)
                            started = True
                        gain = {"shy": .89, "gentle": .88, "thinking": .94, "relieved": .95}.get(mood, 1.)
                        data = (np.clip(wave * gain, -1, 1)*32767).astype("<i2").tobytes()
                        metrics = {}
                        if samples == 0:
                            now = time.perf_counter()
                            metrics["workerMs"] = round((now - begin)*1000)
                            if gate is not None and gate.first_step is not None:
                                metrics["decodeMs"] = round((now - gate.first_step)*1000)
                        send("chunk",seq,base64.b64encode(data).decode("ascii"), **metrics)
                        samples+=len(data)//2
                        if active_pause is not None:
                            active_pause.update(data)
                        if draft is not None:
                            draft.update(data)
                        if focus:
                            block.extend(data)
                            base=samples-len(block)//2
                            if offset==0:
                                # Quote starts a later phrase. Its first voiced sample
                                # is already exact, no recognition pass is required.
                                lead=np.flatnonzero(np.abs(wave)>.012)
                                if len(lead):
                                    send("focus",seq,str(samples-len(wave)+int(lead[0])))
                                    focus=False
                            elif len(block)//2>=threshold and attempts<3:
                                locator.submit(seq,base,block,part,quote)
                                submitted=len(block)
                                attempts+=1
                                threshold+=frames*1920
                    if focus and started and offset and seq==latest and submitted<len(block):
                        locator.submit(seq,samples-len(block)//2,block,part,quote)
                    if not started and seq == latest:
                        raise ValueError("empty segment")
            if active_pause is not None:
                # Completed drafts need only the bound for subsequent adoption.
                active_pause.audio = None
            if seq == latest:
                send("end",seq)
        except torch.cuda.OutOfMemoryError:
            if msg.get("prepare"):
                # A speculative failure belongs to its sequence. The player
                # reports it only if Speak has already adopted this stream.
                draft = None
                if seq == latest:
                    send("draft_oom", seq)
                continue
            send("oom",seq)
            return
        except Exception as e:
            draft = None
            print("Speech inference:",type(e).__name__, file=sys.stderr)
            if seq == latest:
                send("failed",seq)

if __name__ == "__main__":
    try:
        run()
    except Exception as error:
        traceback.print_exc()
        torch = sys.modules.get("torch")
        exhausted = torch is not None and isinstance(error, getattr(torch, "OutOfMemoryError", ()))
        send("oom" if exhausted else "offline")
