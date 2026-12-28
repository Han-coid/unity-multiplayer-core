import request from '@/utils/request'

export function login(data) {
  return request({
    url: '/OnlineServer/v1/Background/login',
    method: 'post',
    data
  })
}

export function getInfo(token) {
  return request({
    url: '/OnlineServer/v2/Background/userInfo',
    method: 'get',
    params: { token }
  })
}

export function logout() {
  return request({
    url: '/OnlineServer/v2/Background/logout',
    method: 'post'
  })
}

export function getUserByUserName(query) {
  return request({
    url: '/OnlineServer/v2/Background/getUserByUserName',
    method: 'get',
    params: query
  })
}

export function updateUser(data) {
  return request({
    url: '/OnlineServer/v2/Background/updateUser',
    method: 'post',
    data
  })
}

export function getRoutes() {
  return request({
    url: '/OnlineServer/v2/Background/getRoutes',
    method: 'get'
  })
}

export function getRoutesByUid(uid) {
  return request({
    url: '/OnlineServer/v2/Background/getRoutesByUid',
    method: 'get',
    params: { uid }
  })
}

export function getRoles() {
  return request({
    url: '/OnlineServer/v2/Background/getRoles',
    method: 'get'
  })
}

export function createRole(data) {
  return request({
    url: '/OnlineServer/v2/Background/createRole',
    method: 'post',
    data
  })
}

export function updateRole(data) {
  return request({
    url: '/OnlineServer/v2/Background/updateRole',
    method: 'post',
    data
  })
}
