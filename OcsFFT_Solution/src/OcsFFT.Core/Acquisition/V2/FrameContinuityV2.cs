using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Exact half-open sample ranges associated with one accepted frame.
    /// A zero length is absent. These are grid positions, not channel-summed samples.</summary>
    public readonly struct FrameContinuityResult
    {
        public readonly ulong ImplicitGapStart, ImplicitGapCount, ExplicitGapStart, ExplicitGapCount;
        public readonly ulong MissingFrameSequences;
        public FrameContinuityResult(ulong start, ulong missing, ulong explicitStart,
            ulong explicitCount, ulong sequences)
        { ImplicitGapStart = start; ImplicitGapCount = missing; ExplicitGapStart = explicitStart;
          ExplicitGapCount = explicitCount; MissingFrameSequences = sequences; }
    }

    /// <summary>
    /// Ordered, single-owner session ledger. First sequence/grid position are
    /// negotiated out of band, not learned from the first delivered packet.
    /// Source must supply genuinely exact G; this class cannot validate hardware
    /// timing or reconstruct unknown tail loss. Failed observations change no state.
    /// </summary>
    public sealed class FrameContinuityV2
    {
        private readonly ulong _stream;
        private readonly uint _channels;
        private readonly byte _bytes;
        private ulong _nextSequence, _nextSample, _rateNum, _rateDen, _rateEpoch;
        private bool _hasRate, _sequenceExhausted, _finished, _firstMustMatchRate;
        public bool Finished { get { return _finished; } }
        public ulong DataSamples { get; private set; }
        public ulong ImplicitGapSamples { get; private set; }
        public ulong ExplicitGapSamples { get; private set; }
        public ulong MissingFrameSequences { get; private set; }
        public ulong NextSample { get { return _nextSample; } }
        public ulong NextSequence { get { return _nextSequence; } }

        public FrameContinuityV2(ulong streamId, uint channelMask, byte bytesPerSample,
            ulong firstSequence, ulong firstSample)
        {
            if (streamId == 0 || channelMask == 0 || (bytesPerSample != 1 && bytesPerSample != 2))
                throw new ArgumentOutOfRangeException("streamId", "Invalid negotiated stream format.");
            _stream = streamId; _channels = channelMask; _bytes = bytesPerSample;
            _nextSequence = firstSequence; _nextSample = firstSample;
        }

        /// <summary>Negotiated sessions must also pin the initial rate/epoch;
        /// otherwise a valid-looking first frame could silently change it.</summary>
        public FrameContinuityV2(ulong streamId, uint channelMask, byte bytesPerSample,
            ulong firstSequence, ulong firstSample, ulong rateNumerator, ulong rateDenominator, ulong rateEpoch)
            : this(streamId,channelMask,bytesPerSample,firstSequence,firstSample)
        {
            if(rateNumerator==0 || rateDenominator==0) throw new ArgumentOutOfRangeException("rateNumerator");
            _rateNum=rateNumerator; _rateDen=rateDenominator; _rateEpoch=rateEpoch; _hasRate=true; _firstMustMatchRate=true;
        }

        public bool TryAccept(FrameV2 frame, out FrameContinuityResult result)
        {
            result = default(FrameContinuityResult);
            if (_finished || _sequenceExhausted || frame.StreamId != _stream || frame.ChannelMask != _channels ||
                frame.BytesPerSample != _bytes || frame.Sequence < _nextSequence ||
                frame.FirstSample < _nextSample || frame.Count == 0 ||
                frame.FirstSample > ulong.MaxValue - frame.Count) return false;
            if (_hasRate)
            {
                if (_firstMustMatchRate && (frame.RateEpoch != _rateEpoch || frame.RateNumerator != _rateNum || frame.RateDenominator != _rateDen)) return false;
                if (frame.RateEpoch == _rateEpoch)
                {
                    if (frame.RateNumerator != _rateNum || frame.RateDenominator != _rateDen) return false;
                }
                else if (_rateEpoch == ulong.MaxValue || frame.RateEpoch != _rateEpoch + 1 ||
                    (frame.RateNumerator == _rateNum && frame.RateDenominator == _rateDen)) return false;
            }
            ulong missing = frame.FirstSample - _nextSample;
            ulong sequences = frame.Sequence - _nextSequence;
            ulong explicitCount = frame.IsGap ? frame.Count : 0;
            ulong dataCount = frame.IsGap ? 0UL : frame.Count;
            if (ImplicitGapSamples > ulong.MaxValue - missing || ExplicitGapSamples > ulong.MaxValue - explicitCount ||
                DataSamples > ulong.MaxValue - dataCount || MissingFrameSequences > ulong.MaxValue - sequences)
                return false;
            result = new FrameContinuityResult(_nextSample, missing,
                frame.FirstSample, explicitCount, sequences);
            ImplicitGapSamples += missing; ExplicitGapSamples += explicitCount;
            DataSamples += dataCount; MissingFrameSequences += sequences;
            _nextSample = frame.FirstSample + frame.Count;
            _sequenceExhausted = frame.Sequence == ulong.MaxValue;
            _nextSequence = _sequenceExhausted ? ulong.MaxValue : frame.Sequence + 1;
            _rateNum = frame.RateNumerator; _rateDen = frame.RateDenominator;
            _rateEpoch = frame.RateEpoch; _hasRate = true; _firstMustMatchRate = false;
            return true;
        }

        /// <summary>Close only against an independently trusted terminal
        /// witness, not socket EOF. Both arguments are exclusive positions.
        /// Tail loss is explicit; a peer unable to witness physical production
        /// must not invent this message. Terminal sequence wrap is unsupported.</summary>
        public bool TryFinish(ulong terminalNextSequence, ulong terminalNextSample,
            out FrameContinuityResult result)
        {
            result = default(FrameContinuityResult);
            if (_finished || _sequenceExhausted || terminalNextSequence < _nextSequence ||
                terminalNextSample < _nextSample) return false;
            ulong missing = terminalNextSample - _nextSample;
            ulong sequences = terminalNextSequence - _nextSequence;
            if (ImplicitGapSamples > ulong.MaxValue - missing ||
                MissingFrameSequences > ulong.MaxValue - sequences) return false;
            result = new FrameContinuityResult(_nextSample, missing, 0, 0, sequences);
            ImplicitGapSamples += missing;
            MissingFrameSequences += sequences;
            _nextSample = terminalNextSample;
            _nextSequence = terminalNextSequence;
            _finished = true;
            return true;
        }
    }
}
