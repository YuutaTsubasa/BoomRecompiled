#include <errno.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#include <windows.h>
#endif
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/error.h>
#include <libavutil/mem.h>

static int emit(AVFrame *frame, int width, int height)
{
    if (frame->width != width || frame->height != height ||
        (frame->format != AV_PIX_FMT_YUV420P && frame->format != AV_PIX_FMT_YUVJ420P &&
         frame->format != AV_PIX_FMT_YUVA420P))
        return AVERROR_INVALIDDATA;
    if (fputs("FRAME\n", stdout) == EOF)
        return AVERROR(EIO);
    for (int plane = 0; plane < 3; plane++) {
        int rows = plane ? (height + 1) / 2 : height;
        size_t bytes = plane ? (width + 1) / 2 : width;
        const uint8_t *src = frame->data[plane];
        for (int y = 0; y < rows; y++, src += frame->linesize[plane]) {
            if (fwrite(src, 1, bytes, stdout) != bytes)
                return AVERROR(EIO);
        }
    }
    return 0;
}

static int decode(const char *path)
{
    AVFormatContext *input = NULL;
    AVCodecContext *decoder = NULL;
    AVFrame *frame = NULL;
    AVPacket *packet = NULL;
    int result = avformat_open_input(&input, path, av_find_input_format("bink"), NULL);
    if (result < 0)
        goto finish;
    int index = av_find_best_stream(input, AVMEDIA_TYPE_VIDEO, -1, -1, NULL, 0);
    if (index < 0) {
        result = index;
        goto finish;
    }
    AVStream *stream = input->streams[index];
    const AVCodec *codec = avcodec_find_decoder(stream->codecpar->codec_id);
    if (!codec) {
        result = AVERROR_DECODER_NOT_FOUND;
        goto finish;
    }
    decoder = avcodec_alloc_context3(codec);
    packet = av_packet_alloc();
    frame = av_frame_alloc();
    if (!decoder || !packet || !frame) {
        result = AVERROR(ENOMEM);
        goto finish;
    }
    result = avcodec_parameters_to_context(decoder, stream->codecpar);
    if (result < 0)
        goto finish;
    decoder->thread_count = 2;
    result = avcodec_open2(decoder, codec, NULL);
    if (result < 0)
        goto finish;
    int width = decoder->width, height = decoder->height;
    AVRational rate = stream->avg_frame_rate;
    if (width <= 0 || height <= 0 || rate.num <= 0 || rate.den <= 0) {
        result = AVERROR_INVALIDDATA;
        goto finish;
    }
    if (printf("YUV4MPEG2 W%d H%d F%d:%d Ip A1:1 C420jpeg XCOLORRANGE=FULL\n",
               width, height, rate.num, rate.den) < 0) {
        result = AVERROR(EIO);
        goto finish;
    }
    int64_t frames = 0;
    for (;;) {
        int read = av_read_frame(input, packet);
        if (read < 0 && read != AVERROR_EOF) {
            result = read;
            goto finish;
        }
        if (read >= 0 && packet->stream_index != index) {
            av_packet_unref(packet);
            continue;
        }
        result = avcodec_send_packet(decoder, read == AVERROR_EOF ? NULL : packet);
        av_packet_unref(packet);
        if (result < 0)
            goto finish;
        while ((result = avcodec_receive_frame(decoder, frame)) >= 0) {
            result = emit(frame, width, height);
            av_frame_unref(frame);
            if (result < 0)
                goto finish;
            frames++;
        }
        if (result == AVERROR_EOF)
            break;
        if (result != AVERROR(EAGAIN) || read == AVERROR_EOF)
            goto finish;
    }
    if (frames != stream->duration)
        result = AVERROR_INVALIDDATA;
    else
        result = fflush(stdout) ? AVERROR(EIO) : 0;

finish:
    av_frame_free(&frame);
    av_packet_free(&packet);
    avcodec_free_context(&decoder);
    avformat_close_input(&input);
    return result;
}

#ifdef _WIN32
int wmain(int argc, wchar_t **argv)
#else
int main(int argc, char **argv)
#endif
{
    if (argc != 2) {
        fputs("Expected one Bink video filename\n", stderr);
        return 1;
    }
#ifdef _WIN32
    if (_setmode(_fileno(stdout), _O_BINARY) < 0)
        return 1;
    int bytes = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, argv[1], -1, NULL, 0, NULL, NULL);
    char *path = bytes > 0 ? av_malloc(bytes) : NULL;
    if (!path || !WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, argv[1], -1, path, bytes, NULL, NULL)) {
        av_free(path);
        return 1;
    }
    int result = decode(path);
    av_free(path);
#else
    int result = decode(argv[1]);
#endif
    if (result < 0) {
        char message[AV_ERROR_MAX_STRING_SIZE];
        av_strerror(result, message, sizeof(message));
        fprintf(stderr, "Bink video decode failed: %s\n", message);
        return 1;
    }
    return 0;
}
