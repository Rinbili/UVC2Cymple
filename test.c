#include "mouth.h"
#ifdef NDEBUG
#undef NDEBUG
#endif
#include <assert.h>
typedef struct { uint8_t *bytes; unsigned size,off,frame; } Check;

static int verify(void *user,const uint8_t *p,size_t size) {
    Check *v=user;
    assert(size>12 && size<=1412);
    unsigned n=(unsigned)size-12;
    assert(p[0]==5 && !p[1] && (p[2]+256*p[3])==n+8);
    assert(p[4]+256*p[5]==v->off && p[6]+256*p[7]==v->size);
    assert(p[8]+256*p[9]==n && p[10]==2 && p[11]==(uint8_t)v->frame);
    assert(!memcmp(p+12,v->bytes+v->off,n));
    v->off+=n;
    return 1;
}

int main(void) {
    uint8_t a[65540]={0xff,0xd8};
    int sizes[]={4,1399,1400,1401,5206,65535,65536};
    for (int i=0;i<7;i++) {
        int n=sizes[i];
        for(int j=2;j<n-2;j++) a[j]=(uint8_t)j;
        a[n-2]=0xff; a[n-1]=0xd9;
        Check check={a,n,0,254+i};
        int rc=packetize(a,n+3,(uint8_t)check.frame,verify,&check);
        assert(rc==(n<=65535) && check.off==(rc?n:0));
    }
    assert(!jpeg_length(a,2) && !jpeg_length(NULL,9));
    uint8_t h[5]={0};
    assert(is_heartbeat(h,4,23303) && !is_heartbeat(h,5,23303) && !is_heartbeat(h,4,23302));
    h[0]=1; assert(!is_heartbeat(h,4,23303));
    assert(is_private(0xc0a80102) && is_private(0xac100105) && is_private(0x0a000001));
    assert(!is_private(0xc0a801ff) && !is_private(0x08080808));
    Jpeg one,two;
    uint8_t raw[16*8*2]={0};
    for(int i=0;i<128;i++) raw[2*i]=(uint8_t)(i*2);
    assert(!encode_yuv(&one,raw,100,16,8,0,0));
    assert(encode_yuv(&one,raw,sizeof(raw),16,8,32,0));
    for(int i=0;i<128;i++) raw[2*i+1]=raw[2*i];
    assert(encode_yuv(&two,raw,sizeof(raw),16,8,0,1));
    assert(one.len==two.len && !memcmp(one.data,two.data,one.len));
    assert(jpeg_length(one.data,one.len)==one.len);
    FILE *f=fopen("build/test.jpg","wb");
    assert(f && fwrite(one.data,1,one.len,f)==one.len);
    fclose(f);
    puts("PASS: JPEG, YUYV/UYVY, packet lengths, reassembly, frame wrap, LAN and heartbeat checks");
}
