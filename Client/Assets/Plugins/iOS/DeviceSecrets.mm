#import <Foundation/Foundation.h>
#import <Security/Security.h>
#include <string.h>

// 서버별로 분리한 키체인 항목만 찾는다.
static NSMutableDictionary *PuzzleUidQuery(const char *key)
{
    NSString *account = key ? [NSString stringWithUTF8String:key] : nil;
    if (account.length == 0)
    {
        return nil;
    }
    return [@{
        (__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService: @"PuzzleGame.Session.v1",
        (__bridge id)kSecAttrAccount: account
    } mutableCopy];
}

// Unity에서 반환 문자열을 해제할 수 있도록 성공과 오류 모두 복사본을 전달한다.
extern "C" const char *PuzzleUidRead(const char *key)
{
    @autoreleasepool
    {
        NSMutableDictionary *query = PuzzleUidQuery(key);
        if (!query)
        {
            return strdup("!");
        }
        query[(__bridge id)kSecReturnData] = @YES;
        CFTypeRef result = NULL;
        OSStatus status = SecItemCopyMatching((__bridge CFDictionaryRef)query, &result);
        if (status == errSecItemNotFound)
        {
            return NULL;
        }
        if (status != errSecSuccess || !result)
        {
            return strdup("!");
        }
        NSData *data = CFBridgingRelease(result);
        NSString *token = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
        return strdup(token.length > 0 ? token.UTF8String : "!");
    }
}

// 기존 항목은 먼저 지우지 않고 값만 갱신한다. 새 항목은 이 기기가 잠금 해제된 동안에만 읽는다.
extern "C" int PuzzleUidWrite(const char *key, const char *token)
{
    @autoreleasepool
    {
        NSMutableDictionary *query = PuzzleUidQuery(key);
        if (!query || !token || !*token)
        {
            return errSecParam;
        }
        NSData *data = [NSData dataWithBytes:token length:strlen(token)];
        NSDictionary *attributes = @{(__bridge id)kSecValueData: data};
        OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)query, (__bridge CFDictionaryRef)attributes);
        if (status != errSecItemNotFound)
        {
            return status;
        }
        query[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleWhenUnlockedThisDeviceOnly;
        query[(__bridge id)kSecValueData] = data;
        return SecItemAdd((__bridge CFDictionaryRef)query, NULL);
    }
}

// 이전 삭제가 이미 끝난 경우에도 성공으로 처리한다.
extern "C" int PuzzleUidClear(const char *key)
{
    @autoreleasepool
    {
        NSMutableDictionary *query = PuzzleUidQuery(key);
        if (!query)
        {
            return errSecParam;
        }
        OSStatus status = SecItemDelete((__bridge CFDictionaryRef)query);
        return status == errSecItemNotFound ? errSecSuccess : status;
    }
}
