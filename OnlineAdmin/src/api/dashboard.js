import request from '@/utils/request'

export function getDashboardData() {
  return request({
    url: '/OnlineServer/v2/Background/getDashboardData',
    method: 'get'
  })
}
