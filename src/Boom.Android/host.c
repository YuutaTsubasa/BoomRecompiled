#include <android/log.h>
#include <dirent.h>
#include <jni.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#define LOG(...) __android_log_print(ANDROID_LOG_INFO, "Boom", __VA_ARGS__)
extern JNIEnv *SDL_GetAndroidJNIEnv(void);
extern jobject SDL_GetAndroidActivity(void);
extern int coreclr_initialize(const char *, const char *, int, const char **, const char **, void **, unsigned *);
extern int coreclr_execute_assembly(void *, unsigned, int, const char **, const char *, unsigned *);
extern int coreclr_set_error_writer(void (*writer)(const char *));

int boomStart(const char *id, const char *directory, const char *args)
{
    JNIEnv *env = SDL_GetAndroidJNIEnv();
    if (!env || (*env)->PushLocalFrame(env, 8) < 0) return -1;
    jobject activity = SDL_GetAndroidActivity();
    jclass cls = activity ? (*env)->GetObjectClass(env, activity) : NULL;
    jmethodID start = cls ? (*env)->GetMethodID(env, cls, "startGame",
        "(Ljava/lang/String;Ljava/lang/String;Ljava/lang/String;)V") : NULL;
    if (start) {
        jstring game = (*env)->NewStringUTF(env, id);
        jstring cwd = (*env)->NewStringUTF(env, directory);
        jstring options = (*env)->NewStringUTF(env, args);
        if (game && cwd && options) (*env)->CallVoidMethod(env, activity, start, game, cwd, options);
    }
    int failed = !start || (*env)->ExceptionCheck(env);
    if (failed) (*env)->ExceptionClear(env);
    (*env)->PopLocalFrame(env, NULL);
    return failed ? -1 : 0;
}

int boomImport(const char *id)
{
    JNIEnv *env = SDL_GetAndroidJNIEnv();
    if (!env || (*env)->PushLocalFrame(env, 4) < 0) return -1;
    jobject activity = SDL_GetAndroidActivity();
    jclass cls = activity ? (*env)->GetObjectClass(env, activity) : NULL;
    jmethodID pick = cls ? (*env)->GetMethodID(env, cls, "pickImport", "(Ljava/lang/String;)I") : NULL;
    int result = -1;
    if (pick) {
        jstring game = id ? (*env)->NewStringUTF(env, id) : NULL;
        if (!id || game) result = (*env)->CallIntMethod(env, activity, pick, game);
    }
    if ((*env)->ExceptionCheck(env)) {
        (*env)->ExceptionClear(env);
        result = -1;
    }
    (*env)->PopLocalFrame(env, NULL);
    return result;
}

// CoreCLR 11 host_runtime_contract. Android separates APK native libraries
// from the extracted managed runtime, including System.Private.CoreLib.
static size_t property(const char *key, char *buffer, size_t capacity, void *context)
{
    if (strcmp(key, "SYSTEM_CORELIB_DIRECTORY")) return (size_t)-1;
    size_t bytes = strlen(context) + 1;
    if (bytes <= capacity) memcpy(buffer, context, bytes);
    return bytes;
}

static struct {
    size_t size;
    void *context;
    size_t (*get_property)(const char *, char *, size_t, void *);
    void (*unused[4])(void);
} contract = {sizeof(contract), NULL, property, {NULL}};

static void report(const char *message) { LOG("%s", message); }

// Only the APK's shared assemblies participate in runtime probing.
static char *assemblies(const char *base)
{
    DIR *dir = opendir(base);
    if (!dir) return NULL;
    char *list = NULL;
    size_t length = 0;
    FILE *stream = open_memstream(&list, &length);
    if (!stream) { closedir(dir); return NULL; }
    struct dirent *entry;
    while ((entry = readdir(dir))) {
        const char *name = entry->d_name;
        size_t n = strlen(name);
        if (n > 4 && !strcmp(name+n-4, ".dll")) fprintf(stream, "%s/%s:", base, name);
    }
    closedir(dir);
    if (fclose(stream) || !length) { free(list); return NULL; }
    list[length-1] = 0;
    return list;
}

int SDL_main(int argc, char **argv)
{
    if (argc != 7 || chdir(argv[3])) { LOG("Invalid startup arguments (%d)", argc); return 1; }
    setenv("HOME", argv[3], 1);
    setenv("SDL_TOUCH_MOUSE_EVENTS", "1", 1);
    setenv("TMPDIR", argv[3], 1);
    if (argv[6][0] == '1') setenv("SDL_AUDIODRIVER", "dummy", 1);
    const char *base = argv[1], *native = argv[2], *app = argv[4];
    char *tpa = assemblies(base), *root = NULL;
    if (!tpa || asprintf(&root, "%s/", base) < 0) { free(tpa); return 1; }
    contract.context = strdup(base);
    if (!contract.context) { free(tpa); free(root); return 1; }
    char address[32];
    snprintf(address, sizeof address, "%p", (void *)&contract);
    const char *keys[] = {"HOST_RUNTIME_CONTRACT", "TRUSTED_PLATFORM_ASSEMBLIES", "APP_CONTEXT_BASE_DIRECTORY",
        "NATIVE_DLL_SEARCH_DIRECTORIES", "System.Globalization.Invariant", "APP_PATHS"};
    const char *values[] = {address, tpa, root, native, "true", base};
    void *host;
    unsigned domain;
    coreclr_set_error_writer(report);
    int rc = coreclr_initialize(app, "Boom", sizeof(keys)/sizeof(*keys), keys, values, &host, &domain);
    free(root);
    free(tpa);
    if (rc < 0) { LOG("CoreCLR initialization failed: %x", rc); return 1; }
    const char *args[64];
    int count = 0;
    char *cursor = argv[5];
    while (*cursor) {
        if (count == 64) return 1;
        args[count++] = strsep(&cursor, "\n");
        if (!cursor) break;
    }
    unsigned result = 1;
    LOG("Starting %s", strrchr(app, '/')+1);
    rc = coreclr_execute_assembly(host, domain, count, args, app, &result);
    LOG("Managed exit %u (host %x)", result, rc);
    return rc < 0 ? 1 : (int)result;
}
